// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the AutoMod review queue (moderation.md J.1, S066 done-when: "a mod approves a held message from the
/// dashboard"): a hold enqueues a pending row with the sender resolved as a real user, a moderator lists the
/// pending queue, resolving it relays through Helix and only THEN flips the local status — a Helix failure leaves
/// the row pending so the moderator can retry — and an external Twitch-reported resolution closes a row with no
/// resolver attributed.
/// </summary>
public sealed class ModerationQueueServiceTests
{
    // A runner with no services fails open (returns null), so these tests keep covering the queue path alone.
    private static SpamDefenseRunner NoSpamCheck() =>
        new(
            new ServiceCollection()
                .BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SpamDefenseRunner>.Instance
        );

    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8a");
    private static string BroadcasterId => Tenant.ToString();
    private static readonly Guid SenderGuid = Guid.Parse("019f2900-0000-7000-8000-000000000002");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChannelChatHoldAndAutoModHold_ShareOneQueueRow_AndApprovalReleasesText(
        bool chatFirst
    )
    {
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync();
        ChatUserMessageHeldQueueHandler chatHold = new(service, NoSpamCheck());
        AutoModMessageHeldQueueHandler autoModHold = new(service, NoSpamCheck(), moderation);
        HeldTextService heldText = new(db, TimeProvider.System);
        ChatUserMessageHeldEvent chatEvent = new()
        {
            BroadcasterId = Tenant,
            UserId = "9001",
            UserDisplayName = "chatter",
            UserLogin = "chatter",
            MessageId = "shared-message",
            Text = "held viewer words",
        };

        AutoModMessageHeldEvent autoModEvent = new()
        {
            BroadcasterId = Tenant,
            UserId = "9001",
            UserDisplayName = "chatter",
            UserLogin = "chatter",
            MessageId = "shared-message",
            Text = "held viewer words",
            Category = "aggression",
            Level = 1,
            HeldAt = DateTimeOffset.UtcNow,
        };
        if (chatFirst)
        {
            await chatHold.HandleAsync(chatEvent);
            await autoModHold.HandleAsync(autoModEvent);
        }
        else
        {
            await autoModHold.HandleAsync(autoModEvent);
            await chatHold.HandleAsync(chatEvent);
        }

        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        row.Source.Should().Be(ModerationQueueSource.AutoMod);
        row.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        (await heldText.IsTextHeldAsync(Tenant, "9001", "held viewer words")).Should().BeTrue();

        await service.ResolveAsync(
            BroadcasterId,
            row.Id,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        (await heldText.IsTextHeldAsync(Tenant, "9001", "held viewer words")).Should().BeFalse();
        await moderation
            .Received(1)
            .ManageHeldAutoModMessageAsync(
                Tenant,
                "shared-message",
                true,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChannelChatHoldAlone_UsesTheAutoModReviewEndpoint()
    {
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync();
        ChatUserMessageHeldQueueHandler hold = new(service, NoSpamCheck());
        await hold.HandleAsync(
            new ChatUserMessageHeldEvent
            {
                BroadcasterId = Tenant,
                UserId = "9001",
                UserDisplayName = "chatter",
                UserLogin = "chatter",
                MessageId = "chat-only-hold",
                Text = "review this",
            }
        );
        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        row.Source.Should().Be(ModerationQueueSource.AutoMod);

        await service.ResolveAsync(
            BroadcasterId,
            row.Id,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        row.Status.Should().Be(ModerationQueueStatus.Approved);
        await moderation
            .Received(1)
            .ManageHeldAutoModMessageAsync(
                Tenant,
                "chat-only-hold",
                true,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChannelChatUpdate_DenialKeepsTheMessageHeld()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        ChatUserMessageHeldQueueHandler hold = new(service, NoSpamCheck());
        ChatUserMessageUpdatedQueueHandler update = new(service);
        ChatUserMessageHeldEvent held = new()
        {
            BroadcasterId = Tenant,
            UserId = "9001",
            UserDisplayName = "chatter",
            UserLogin = "chatter",
            MessageId = "chat-hold-1",
            Text = "denied words",
        };
        await hold.HandleAsync(held);
        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        row.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await update.HandleAsync(
            new ChatUserMessageUpdatedEvent
            {
                BroadcasterId = Tenant,
                UserId = "9001",
                UserDisplayName = "chatter",
                UserLogin = "chatter",
                MessageId = "chat-hold-1",
                Text = "denied words",
                Status = "denied",
            }
        );

        row.Status.Should().Be(ModerationQueueStatus.Denied);
        HeldTextService heldText = new(db, TimeProvider.System);
        (await heldText.IsTextHeldAsync(Tenant, "9001", "denied words")).Should().BeTrue();
    }

    [Theory]
    [InlineData("approved", ModerationQueueStatus.Approved, false)]
    [InlineData("denied", ModerationQueueStatus.Denied, true)]
    public async Task ChannelChatUpdateBeforeHold_PreservesTheResolution(
        string status,
        ModerationQueueStatus expectedStatus,
        bool expectedHeld
    )
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        ChatUserMessageUpdatedQueueHandler update = new(service);
        ChatUserMessageHeldQueueHandler hold = new(service, NoSpamCheck());
        await update.HandleAsync(
            new ChatUserMessageUpdatedEvent
            {
                BroadcasterId = Tenant,
                UserId = "9001",
                UserDisplayName = "chatter",
                UserLogin = "chatter",
                MessageId = "update-first",
                Text = "reviewed words",
                Status = status,
            }
        );
        await hold.HandleAsync(
            new ChatUserMessageHeldEvent
            {
                BroadcasterId = Tenant,
                UserId = "9001",
                UserDisplayName = "chatter",
                UserLogin = "chatter",
                MessageId = "update-first",
                Text = "reviewed words",
            }
        );

        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        row.Status.Should().Be(expectedStatus);
        row.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        HeldTextService heldText = new(db, TimeProvider.System);
        (await heldText.IsTextHeldAsync(Tenant, "9001", "reviewed words"))
            .Should()
            .Be(expectedHeld);
    }

    private static async Task<(
        ModerationQueueService Service,
        ModerationServiceTestDbContext Db,
        ITwitchModerationApi Moderation
    )> BuildAsync(
        Result? relayResult = null,
        IModerationService? actions = null,
        IEventBus? events = null
    )
    {
        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = "1001",
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        await db.SaveChangesAsync();

        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new UserDto(
                        SenderGuid.ToString(),
                        "chatter",
                        "Chatter",
                        null,
                        null,
                        default,
                        default
                    )
                )
            );

        ITwitchModerationApi moderation = Substitute.For<ITwitchModerationApi>();
        moderation
            .ManageHeldAutoModMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(relayResult ?? Result.Success());

        ModerationQueueService service = new(
            db,
            users,
            moderation,
            actions ?? Substitute.For<IModerationService>(),
            events ?? Substitute.For<IEventBus>(),
            TimeProvider.System,
            Substitute.For<Microsoft.Extensions.Logging.ILogger<ModerationQueueService>>()
        );
        return (service, db, moderation);
    }

    [Fact]
    public async Task EnqueueHeldMessageAsync_ResolvesTheSender_AndStoresAPendingRow()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();

        Result<Guid> result = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-1",
            "9001",
            "chatter",
            "you are all idiots",
            "aggression"
        );

        result.IsSuccess.Should().BeTrue();
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.BroadcasterId.Should().Be(Tenant);
        stored.Source.Should().Be(ModerationQueueSource.AutoMod);
        stored.Status.Should().Be(ModerationQueueStatus.Pending);
        stored.TargetUserId.Should().Be(SenderGuid);
        stored.TargetTwitchUserId.Should().Be("9001");
        stored.AutoModMessageId.Should().Be("amsg-1");
        stored.AutoModCategory.Should().Be("aggression");
    }

    [Fact]
    public async Task EnqueueFlagAsync_StoresOnePendingFlagWithTheReason_AndNoHeldMessage()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();

        Result<Guid> result = await service.EnqueueFlagAsync(
            Tenant,
            ModerationQueueSource.HeatThreshold,
            SenderGuid,
            "9001",
            "chatter",
            "Heat reached 85 (threshold 80)."
        );

        result.IsSuccess.Should().BeTrue();
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Id.Should().Be(result.Value);
        stored.Source.Should().Be(ModerationQueueSource.HeatThreshold);
        stored.Status.Should().Be(ModerationQueueStatus.Pending);
        stored.TargetUserId.Should().Be(SenderGuid);
        stored.TargetTwitchUserId.Should().Be("9001");
        stored.TargetUsernameSnapshot.Should().Be("chatter");
        stored.MessageContentSnapshot.Should().Be("Heat reached 85 (threshold 80).");
        stored.AutoModMessageId.Should().BeNull();
    }

    [Fact]
    public async Task EnqueueFlagAsync_WhileTheSameViewerHasAPendingFlag_ReturnsThatRowAndAddsNone()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        Result<Guid> first = await service.EnqueueFlagAsync(
            Tenant,
            ModerationQueueSource.HeatThreshold,
            SenderGuid,
            "9001",
            "chatter",
            "first"
        );

        Result<Guid> second = await service.EnqueueFlagAsync(
            Tenant,
            ModerationQueueSource.HeatThreshold,
            SenderGuid,
            "9001",
            "chatter",
            "second"
        );

        second.Value.Should().Be(first.Value);
        (await db.ModerationQueueItems.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ResolveAsync_AFlagWithNoHeldMessage_IsResolvedLocally_WithoutCallingHelix()
    {
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync();
        Result<Guid> flagged = await service.EnqueueFlagAsync(
            Tenant,
            ModerationQueueSource.HeatThreshold,
            SenderGuid,
            "9001",
            "chatter",
            "Heat reached 85 (threshold 80)."
        );
        Guid moderatorId = Guid.NewGuid();

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            flagged.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            moderatorId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        await moderation
            .DidNotReceiveWithAnyArgs()
            .ManageHeldAutoModMessageAsync(default, default!, default);
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Approved);
        stored.ResolvedByUserId.Should().Be(moderatorId);
    }

    [Fact]
    public async Task ListAsync_FiltersByStatus_AndRejectsAnUnknownStatus()
    {
        (ModerationQueueService service, _, _) = await BuildAsync();
        await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-1",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<List<ModerationQueueItemDto>> pending = await service.ListAsync(
            BroadcasterId,
            "pending"
        );
        pending.IsSuccess.Should().BeTrue();
        pending.Value.Should().ContainSingle();

        Result<List<ModerationQueueItemDto>> approved = await service.ListAsync(
            BroadcasterId,
            "approved"
        );
        approved.Value.Should().BeEmpty();

        Result<List<ModerationQueueItemDto>> bad = await service.ListAsync(BroadcasterId, "bogus");
        bad.IsFailure.Should().BeTrue();
        bad.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task ResolveAsync_Approve_RelaysThroughHelix_ThenFlipsTheRowAndRecordsTheModerator()
    {
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-1",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        Guid moderatorId = Guid.NewGuid();

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            moderatorId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Item.Status.Should().Be("approved");
        await moderation
            .Received(1)
            .ManageHeldAutoModMessageAsync(Tenant, "amsg-1", true, Arg.Any<CancellationToken>());

        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Approved);
        stored.ResolvedByUserId.Should().Be(moderatorId);
        stored.ResolvedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ResolveAsync_OnAChatFilterItem_RecordsTheVerdictWithoutAskingAutoModToRelease()
    {
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "chat-msg-1",
            "9001",
            "chatter",
            "text",
            "my-filter",
            source: ModerationQueueSource.ChatFilter
        );
        Guid moderatorId = Guid.NewGuid();

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "deny" },
            moderatorId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        await moderation
            .DidNotReceive()
            .ManageHeldAutoModMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Source.Should().Be(ModerationQueueSource.ChatFilter);
        stored.Status.Should().Be(ModerationQueueStatus.Denied);
        stored.ResolvedByUserId.Should().Be(moderatorId);
        stored.ResolutionAction.Should().Be("denied");
    }

    [Fact]
    public async Task ResolveAsync_ADeny_CallsHelixWithApproveFalse()
    {
        (ModerationQueueService service, _, ITwitchModerationApi moderation) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-2",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "deny" },
            Guid.NewGuid().ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Item.Status.Should().Be("denied");
        await moderation
            .Received(1)
            .ManageHeldAutoModMessageAsync(Tenant, "amsg-2", false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveAsync_WhenHelixFails_LeavesTheRowPending()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            relayResult: Result.Failure("Twitch rejected it.", "TWITCH_ERROR")
        );
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-3",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        result.IsFailure.Should().BeTrue();
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Pending);
        stored.ResolvedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task ResolveAsync_ASecondTime_FailsWithoutCallingHelixAgain()
    {
        (ModerationQueueService service, _, ITwitchModerationApi moderation) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-4",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        Result<ResolveModerationQueueItemResultDto> second = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "deny" },
            Guid.NewGuid().ToString()
        );

        second.IsFailure.Should().BeTrue();
        await moderation
            .Received(1)
            .ManageHeldAutoModMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ApplyExternalResolutionAsync_ClosesTheRow_WithNoResolverAttributed()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-5",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        await service.ApplyExternalResolutionAsync(Tenant, "amsg-5", "denied");

        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Denied);
        stored.ResolvedByUserId.Should().BeNull();
        stored.ResolutionAction.Should().Be("denied");
    }

    [Theory]
    [InlineData("approved", 1)]
    [InlineData("denied", 0)]
    [InlineData("expired", 0)]
    public async Task ApplyExternalResolutionAsync_PublishesTheApprovedLine_OnlyForAnApproval(
        string verdict,
        int expectedPublishes
    )
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, _, _) = await BuildAsync(events: events);
        await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-6",
            "9001",
            "chatter",
            "!telsell Dick",
            "swearing"
        );

        await service.ApplyExternalResolutionAsync(Tenant, "amsg-6", verdict);

        await events
            .Received(expectedPublishes)
            .PublishAsync(
                Arg.Is<HeldChatLineApprovedEvent>(e =>
                    e.BroadcasterId == Tenant && e.MessageId == "amsg-6"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("approve", 1)]
    [InlineData("deny", 0)]
    public async Task ResolveAsync_PublishesTheApprovedLine_OnlyForAnApproval(
        string action,
        int expectedPublishes
    )
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, _, _) = await BuildAsync(events: events);
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-7",
            "9001",
            "chatter",
            "!telsell Dick",
            "swearing"
        );

        await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = action },
            Guid.NewGuid().ToString()
        );

        await events
            .Received(expectedPublishes)
            .PublishAsync(
                Arg.Is<HeldChatLineApprovedEvent>(e => e.MessageId == "amsg-7"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ApplyExternalResolutionAsync_ForAnUnknownMessage_IsANoOp()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();

        await service.ApplyExternalResolutionAsync(Tenant, "no-such-message", "approved");

        (await db.ModerationQueueItems.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ResolveAsync_DenyWithBanFollowUp_DeniesOnHelixFirst_ThenBansAsTheOperator()
    {
        IModerationService actions = Substitute.For<IModerationService>();
        actions
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi moderation
        ) = await BuildAsync(actions: actions);
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-10",
            "9001",
            "chatter",
            "buy viewers at scam.example",
            "spam"
        );
        Guid moderatorId = Guid.NewGuid();

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest
            {
                Action = "deny",
                FollowUp = "ban",
                Reason = "promo spam",
            },
            moderatorId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.FollowUpError.Should().BeNull();
        result.Value.Item.ResolutionAction.Should().Be("denied_banned");
        Received.InOrder(() =>
        {
            moderation.ManageHeldAutoModMessageAsync(
                Tenant,
                "amsg-10",
                false,
                Arg.Any<CancellationToken>()
            );
            actions.BanAsync(
                BroadcasterId,
                moderatorId,
                "9001",
                "promo spam",
                null,
                Arg.Any<CancellationToken>()
            );
        });
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Denied);
        stored.ResolutionAction.Should().Be("denied_banned");
    }

    [Fact]
    public async Task ResolveAsync_DenyWithTimeoutFollowUp_PassesTheDurationThrough()
    {
        IModerationService actions = Substitute.For<IModerationService>();
        actions
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            actions: actions
        );
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-11",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        Guid moderatorId = Guid.NewGuid();

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest
            {
                Action = "deny",
                FollowUp = "timeout",
                TimeoutSeconds = 600,
            },
            moderatorId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.FollowUpError.Should().BeNull();
        await actions
            .Received(1)
            .TimeoutAsync(
                BroadcasterId,
                moderatorId,
                "9001",
                600,
                null,
                null,
                Arg.Any<CancellationToken>()
            );
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.ResolutionAction.Should().Be("denied_timeout");
    }

    [Fact]
    public async Task ResolveAsync_WhenTheFollowUpFails_TheDenyStands_AndTheErrorIsSurfaced()
    {
        IModerationService actions = Substitute.For<IModerationService>();
        actions
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<ModerationActionResult>(
                    "The operator has no Twitch token.",
                    "TWITCH_ERROR"
                )
            );
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            actions: actions
        );
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-12",
            "9001",
            "chatter",
            "text",
            "spam"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "deny", FollowUp = "ban" },
            Guid.NewGuid().ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.FollowUpError.Should().Be("The operator has no Twitch token.");
        result.Value.Item.Status.Should().Be("denied");
        result.Value.Item.ResolutionAction.Should().Be("denied");
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Denied);
        stored.ResolutionAction.Should().Be("denied");
    }

    [Fact]
    public async Task ResolveAsync_ApproveWithAFollowUp_FailsValidation_BeforeTouchingHelix()
    {
        (ModerationQueueService service, _, ITwitchModerationApi moderation) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-13",
            "9001",
            "chatter",
            "text",
            "spam"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve", FollowUp = "ban" },
            Guid.NewGuid().ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await moderation
            .DidNotReceiveWithAnyArgs()
            .ManageHeldAutoModMessageAsync(default, default!, default);
    }

    [Fact]
    public async Task ResolveAsync_ATimeoutFollowUpOutOfRange_FailsValidation()
    {
        (ModerationQueueService service, _, _) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-14",
            "9001",
            "chatter",
            "text",
            "spam"
        );

        foreach (int seconds in new[] { 0, 1209601 })
        {
            Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
                BroadcasterId,
                enqueued.Value,
                new ResolveModerationQueueItemRequest
                {
                    Action = "deny",
                    FollowUp = "timeout",
                    TimeoutSeconds = seconds,
                },
                Guid.NewGuid().ToString()
            );
            result.IsFailure.Should().BeTrue();
            result.ErrorCode.Should().Be("VALIDATION_FAILED");
        }
    }

    [Fact]
    public async Task ResolveAsync_AnUnknownAction_FailsValidation_InsteadOfThrowing()
    {
        (ModerationQueueService service, _, _) = await BuildAsync();
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-15",
            "9001",
            "chatter",
            "text",
            "spam"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "yeet" },
            Guid.NewGuid().ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task EnqueueHeldMessageAsync_TheSameHoldTwice_ReturnsTheExistingRow()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();

        Result<Guid> first = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-dup",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        Result<Guid> second = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-dup",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        second.Value.Should().Be(first.Value);
        (await db.ModerationQueueItems.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task EnqueueHeldMessageAsync_AChatFilterHoldOfAnAutoModMessage_ReturnsTheExistingRow()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        Result<Guid> autoMod = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-both",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<Guid> chatFilter = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-both",
            "9001",
            "chatter",
            "text",
            "caps",
            source: ModerationQueueSource.ChatFilter
        );

        chatFilter.Value.Should().Be(autoMod.Value);
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Source.Should().Be(ModerationQueueSource.AutoMod);
        stored.AutoModCategory.Should().Be("swearing");
    }

    // A chat filter or the suspicious-user handler can hold a message before the AutoMod hold for the same
    // message arrives. Only an AutoMod row relays its resolve to Twitch, so the row must become AutoMod's.
    [Fact]
    public async Task EnqueueHeldMessageAsync_AnAutoModHoldOfAChatFilterMessage_MakesTheRowAutoMods()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        Result<Guid> chatFilter = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-late",
            "9001",
            "chatter",
            "text",
            "caps",
            source: ModerationQueueSource.ChatFilter
        );

        Result<Guid> autoMod = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-late",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        autoMod.Value.Should().Be(chatFilter.Value);
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Source.Should().Be(ModerationQueueSource.AutoMod);
        stored.AutoModCategory.Should().Be("swearing");
        stored.Status.Should().Be(ModerationQueueStatus.Pending);
    }

    [Fact]
    public async Task EnqueueHeldMessageAsync_AnAutoModHoldOfAResolvedChatFilterRow_LeavesTheRowAlone()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        Result<Guid> chatFilter = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-done",
            "9001",
            "chatter",
            "text",
            "caps",
            source: ModerationQueueSource.ChatFilter
        );
        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync(i =>
            i.Id == chatFilter.Value
        );
        row.Status = ModerationQueueStatus.Denied;
        await db.SaveChangesAsync();

        Result<Guid> autoMod = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-done",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        autoMod.Value.Should().Be(chatFilter.Value);
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Source.Should().Be(ModerationQueueSource.ChatFilter);
        stored.AutoModCategory.Should().Be("caps");
    }

    [Fact]
    public async Task EnqueueHeldMessageAsync_TheSameMessageIdInAnotherChannel_GetsItsOwnRow()
    {
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync();
        Guid otherTenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8b");

        Result<Guid> mine = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-shared",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        Result<Guid> theirs = await service.EnqueueHeldMessageAsync(
            otherTenant,
            "amsg-shared",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        theirs.Value.Should().NotBe(mine.Value);
        (await db.ModerationQueueItems.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task ResolveAsync_WhenTwitchNoLongerHoldsTheMessage_ClosesTheRowAsExpired_AndTellsTheDashboard()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            relayResult: Result.Failure("not found", TwitchErrorCodes.NotFound),
            events: events
        );
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-gone",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("AUTOMOD_MESSAGE_GONE");
        result.ErrorMessage.Should().Be("Twitch no longer holds this message, so it was closed.");
        ModerationQueueItem stored = await db.ModerationQueueItems.SingleAsync();
        stored.Status.Should().Be(ModerationQueueStatus.Expired);
        stored.ResolutionAction.Should().Be("expired");
        stored.ResolvedAt.Should().NotBeNull();
        stored.ResolvedByUserId.Should().BeNull();
        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<AutoModMessageUpdatedEvent>(e =>
                    e.BroadcasterId == Tenant
                    && e.MessageId == "amsg-gone"
                    && e.UserId == "9001"
                    && e.Status == "expired"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ResolveAsync_WhenTwitchFailsForAnotherReason_LeavesTheRowPending_AndPublishesNothing()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            relayResult: Result.Failure("slow down", TwitchErrorCodes.RateLimited),
            events: events
        );
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-limited",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        Result<ResolveModerationQueueItemResultDto> result = await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "deny" },
            Guid.NewGuid().ToString()
        );

        result.ErrorCode.Should().Be(TwitchErrorCodes.RateLimited);
        (await db.ModerationQueueItems.SingleAsync())
            .Status.Should()
            .Be(ModerationQueueStatus.Pending);
        await events
            .DidNotReceive()
            .PublishAsync(Arg.Any<AutoModMessageUpdatedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExpireStaleAutoModAsync_ClosesOnlyOldPendingAutoModRows_AndReportsTheCount()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            events: events
        );
        DateTime now = DateTime.UtcNow;
        ModerationQueueItem Row(string messageId, ModerationQueueSource source, TimeSpan age) =>
            new()
            {
                BroadcasterId = Tenant,
                Source = source,
                AutoModMessageId = messageId,
                TargetTwitchUserId = "9001",
                TargetUsernameSnapshot = "chatter",
                CreatedAt = now - age,
            };
        db.ModerationQueueItems.AddRange(
            Row("old-1", ModerationQueueSource.AutoMod, TimeSpan.FromHours(3)),
            Row("old-2", ModerationQueueSource.AutoMod, TimeSpan.FromHours(2)),
            Row("fresh", ModerationQueueSource.AutoMod, TimeSpan.FromMinutes(5)),
            Row("old-filter", ModerationQueueSource.ChatFilter, TimeSpan.FromHours(3))
        );
        await db.SaveChangesAsync();

        int closed = await service.ExpireStaleAutoModAsync(TimeSpan.FromHours(1));

        closed.Should().Be(2);
        Dictionary<string, ModerationQueueItem> byId =
            await db.ModerationQueueItems.ToDictionaryAsync(i => i.AutoModMessageId!);
        byId["old-1"].Status.Should().Be(ModerationQueueStatus.Expired);
        byId["old-1"].ResolutionAction.Should().Be("expired");
        byId["old-1"].ResolvedAt.Should().NotBeNull();
        byId["old-2"].Status.Should().Be(ModerationQueueStatus.Expired);
        byId["fresh"].Status.Should().Be(ModerationQueueStatus.Pending);
        byId["old-filter"].Status.Should().Be(ModerationQueueStatus.Pending);
        await events
            .Received(2)
            .PublishAsync(
                Arg.Is<AutoModMessageUpdatedEvent>(e => e.Status == "expired"),
                Arg.Any<CancellationToken>()
            );
    }

    // The chat feed shows each item that needs the streamer at the moment it is held, and updates it in place
    // when anyone resolves it (Stoney 2026-12-22: "i missed a held message ... i need to be able to see all items
    // that require my attention").
    [Fact]
    public async Task AnAutoModHold_TellsTheChatFeed_WhoWhatAndWhy()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (
            ModerationQueueService service,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch
        ) = await BuildAsync(events: events);
        AutoModMessageHeldQueueHandler hold = new(service, NoSpamCheck(), twitch);

        await hold.HandleAsync(
            new AutoModMessageHeldEvent
            {
                BroadcasterId = Tenant,
                UserId = "9001",
                UserDisplayName = "MrDeamonWolf",
                UserLogin = "mrdeamonwolf",
                MessageId = "amsg-feed-1",
                Text = "held for a good reason",
                Category = "aggression",
                Level = 2,
                HeldAt = DateTimeOffset.UtcNow,
            }
        );

        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<ModerationQueueItemChangedEvent>(e =>
                    e.BroadcasterId == Tenant
                    && e.ItemId == row.Id
                    && e.Source == "automod"
                    && e.Status == "pending"
                    && e.TargetTwitchUserId == "9001"
                    && e.TargetUsername == "MrDeamonWolf"
                    && e.Message == "held for a good reason"
                    && e.Category == "aggression"
                    && e.HeldAt == row.CreatedAt
                    && e.ResolvedByName == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheBotsOwnHold_TellsTheChatFeed_WithItsRule()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, _, _) = await BuildAsync(events: events);

        await service.EnqueueHeldMessageAsync(
            Tenant,
            "filter-msg-1",
            "9001",
            "chatter",
            "buy followers",
            "No selling",
            default,
            ModerationQueueSource.ChatFilter
        );

        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<ModerationQueueItemChangedEvent>(e =>
                    e.Source == "chatfilter"
                    && e.Status == "pending"
                    && e.Category == "No selling"
                    && e.Message == "buy followers"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AnotherModeratorsVerdict_ResolvesTheFeedItem_WithTheirName()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, ModerationServiceTestDbContext db, _) = await BuildAsync(
            events: events
        );
        await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-feed-2",
            "9001",
            "chatter",
            "text",
            "swearing"
        );
        AutoModMessageUpdatedQueueHandler update = new(service);

        await update.HandleAsync(
            new AutoModMessageUpdatedEvent
            {
                BroadcasterId = Tenant,
                MessageId = "amsg-feed-2",
                UserId = "9001",
                UserDisplayName = "chatter",
                UserLogin = "chatter",
                ModeratorId = "5005",
                ModeratorDisplayName = "ModHere",
                Status = "denied",
            }
        );

        ModerationQueueItem row = await db.ModerationQueueItems.SingleAsync();
        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<ModerationQueueItemChangedEvent>(e =>
                    e.ItemId == row.Id
                    && e.Status == "denied"
                    && e.ResolvedByName == "ModHere"
                    && e.ResolvedAt != null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ADashboardVerdict_ResolvesTheFeedItem()
    {
        IEventBus events = Substitute.For<IEventBus>();
        (ModerationQueueService service, _, _) = await BuildAsync(events: events);
        Result<Guid> enqueued = await service.EnqueueHeldMessageAsync(
            Tenant,
            "amsg-feed-3",
            "9001",
            "chatter",
            "text",
            "swearing"
        );

        await service.ResolveAsync(
            BroadcasterId,
            enqueued.Value,
            new ResolveModerationQueueItemRequest { Action = "approve" },
            Guid.NewGuid().ToString()
        );

        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<ModerationQueueItemChangedEvent>(e =>
                    e.ItemId == enqueued.Value && e.Status == "approved"
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
