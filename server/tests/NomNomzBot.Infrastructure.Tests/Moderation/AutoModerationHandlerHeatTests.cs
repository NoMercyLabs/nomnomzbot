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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Auto-mod punishments must travel the same road every other punishment travels.
///
/// <para>They did not. The handler called <see cref="ITwitchModerationApi"/> straight, which lands the
/// timeout on Twitch and tells NomNomzBot nothing: <see cref="IModerationService"/> is what emits
/// <c>UserTimedOut</c>/<c>UserBanned</c>, and those events are the only thing
/// <c>ModerationProjectionService</c> turns into heat. So every offence auto-mod caught cost the
/// offender zero heat, and a repeat offender kept arriving at the escalation ladder as a first-timer —
/// the one population the ladder exists for.</para>
///
/// <para>Each test below asserts BOTH halves: the service was used, and Helix was not reached behind
/// its back. Asserting only the first would still pass if someone called both.</para>
/// </summary>
public sealed class AutoModerationHandlerHeatTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-0000000000a1");
    private static readonly Guid OwnerUserId = Guid.Parse("0192d000-0000-7000-8000-0000000000a2");
    private const string OffenderTwitchId = "900777";

    private static async Task<(
        AutoModerationHandler Handler,
        IModerationService Moderation,
        ITwitchModerationApi Twitch
    )> BuildAsync(
        string action,
        int? durationSeconds = null,
        bool withOwner = true,
        IViolationEscalationService? escalation = null,
        IReadOnlyList<ModeratorChatReaderStatus>? liveModerators = null,
        Guid? optedInModerator = null,
        Guid? ownYesModerator = null
    )
    {
        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        if (ownYesModerator is { } ownYes)
            db.ChannelMemberships.Add(
                new()
                {
                    BroadcasterId = Channel,
                    UserId = ownYes,
                    ManagementRole = ManagementRole.Moderator,
                    GrantedAt = DateTime.UtcNow,
                    RemovesSpamInOwnName = true,
                }
            );
        if (optedInModerator is { } optedIn)
            db.ModeratorMassBanOptIns.Add(
                new()
                {
                    OperatorUserId = optedIn,
                    BroadcasterTwitchId = "700777",
                    BroadcasterLogin = "c",
                    Note = "streamer said yes",
                    RecordedAt = DateTime.UtcNow,
                }
            );
        db.Channels.Add(
            new()
            {
                Id = Channel,
                TwitchChannelId = "700777",
                OwnerUserId = withOwner ? OwnerUserId : Guid.Empty,
                IsOnboarded = withOwner,
                Name = "c",
                NameNormalized = "c",
            }
        );
        db.Records.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = OwnerUserId.ToString(),
                RecordType = "moderation_rule",
                Data = $$"""
                {
                  "Name": "no links",
                  "Type": "links",
                  "Action": "{{action}}",
                  "IsEnabled": true,
                  "DurationSeconds": {{durationSeconds?.ToString() ?? "null"}},
                  "Reason": "links are not allowed here"
                }
                """,
            }
        );
        await db.SaveChangesAsync();

        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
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
        moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));

        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();
        twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        IModeratorChatReaders moderatorReaders = Substitute.For<IModeratorChatReaders>();
        moderatorReaders.Snapshot().Returns(_ => liveModerators ?? []);
        IActingModeratorResolverService actingModerator = new ActingModeratorResolverService(
            db,
            moderatorReaders
        );

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton(moderation);
        services.AddSingleton(twitch);
        services.AddSingleton(actingModerator);
        services.AddSingleton(escalation ?? ViolationEscalationDoubles.NotHandled());
        ServiceProvider provider = services.BuildServiceProvider();

        IServiceScopeFactory scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        AutoModerationHandler handler = new(
            scopeFactory,
            new AutoModRuleCache(
                scopeFactory,
                TimeProvider.System,
                NullLogger<AutoModRuleCache>.Instance
            ),
            TestSanction.Held(),
            NullLogger<AutoModerationHandler>.Instance
        );

        return (handler, moderation, twitch);
    }

    private static ChatMessageReceivedEvent LinkMessage() =>
        new()
        {
            MessageId = "m-1",
            BroadcasterId = Channel,
            TwitchBroadcasterId = "700777",
            UserId = OffenderTwitchId,
            UserDisplayName = "Offender",
            UserLogin = "offender",
            Message = "come see https://free-nitro.example",
            Fragments = [],
            IsBroadcaster = false,
            IsModerator = false,
            IsVip = false,
            IsSubscriber = false,
            Badges = [],
        };

    [Fact]
    public async Task ATimeoutRuleFeedsHeatByGoingThroughTheModerationService()
    {
        (
            AutoModerationHandler handler,
            IModerationService moderation,
            ITwitchModerationApi twitch
        ) = await BuildAsync("timeout", durationSeconds: 300);

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                OwnerUserId,
                OffenderTwitchId,
                300,
                "links are not allowed here",
                null,
                Arg.Any<CancellationToken>()
            );

        // The half that was broken: reaching Helix directly is what skipped the heat projection.
        await twitch
            .DidNotReceive()
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ABanRuleFeedsHeatByGoingThroughTheModerationService()
    {
        (
            AutoModerationHandler handler,
            IModerationService moderation,
            ITwitchModerationApi twitch
        ) = await BuildAsync("ban");

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                OwnerUserId,
                OffenderTwitchId,
                "links are not allowed here",
                null,
                Arg.Any<CancellationToken>()
            );

        await twitch
            .DidNotReceive()
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ATimeoutRuleWithNoDurationUsesTheSixtySecondDefault()
    {
        (AutoModerationHandler handler, IModerationService moderation, _) = await BuildAsync(
            "timeout"
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .Received(1)
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                60,
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ATimeoutRuleHandedToTheLadder_IsPunishedOnlyByTheLadder()
    {
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("timeout");
        (AutoModerationHandler handler, IModerationService moderation, _) = await BuildAsync(
            "timeout",
            durationSeconds: 300,
            escalation: escalation
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await escalation
            .Received(1)
            .TryEscalateAsync(
                Channel,
                OffenderTwitchId,
                "offender",
                "Offender",
                "links are not allowed here",
                Arg.Any<CancellationToken>()
            );
        await moderation
            .DidNotReceive()
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ABanRuleHandedToTheLadder_DoesNotAlsoBanOnItsOwn()
    {
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("warn");
        (AutoModerationHandler handler, IModerationService moderation, _) = await BuildAsync(
            "ban",
            escalation: escalation
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .DidNotReceive()
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ATimeoutRuleTheLadderDeclines_StillRunsItsOwnTimeout()
    {
        (AutoModerationHandler handler, IModerationService moderation, _) = await BuildAsync(
            "timeout",
            durationSeconds: 300,
            escalation: ViolationEscalationDoubles.NotHandled()
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                OwnerUserId,
                OffenderTwitchId,
                300,
                "links are not allowed here",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ADeleteOnlyRuleIsNeverCountedAsALadderOffense()
    {
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("timeout");
        (AutoModerationHandler handler, _, ITwitchModerationApi twitch) = await BuildAsync(
            "delete",
            escalation: escalation
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                OwnerUserId,
                "700777",
                "m-1",
                Arg.Any<CancellationToken>()
            );
        await escalation
            .DidNotReceive()
            .TryEscalateAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task DeletingAMessageStillGoesStraightToHelix()
    {
        // A deletion is not an action against the account, so it carries no heat and needs no ledger
        // entry. Routing it through the moderation service would invent an offence that never happened.
        (
            AutoModerationHandler handler,
            IModerationService moderation,
            ITwitchModerationApi twitch
        ) = await BuildAsync("delete");

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                OwnerUserId,
                "700777",
                "m-1",
                Arg.Any<CancellationToken>()
            );

        await moderation
            .DidNotReceive()
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AChannelThatIsNotOnboardedAndHasNoLiveModerator_ActionsNobody()
    {
        // Not onboarded and nobody is currently moderating the channel's chat: there is no identity to
        // sign the action with, and falling back to the direct Helix call would "work" and silently
        // reopen the hole this class exists to close.
        (
            AutoModerationHandler handler,
            IModerationService moderation,
            ITwitchModerationApi twitch
        ) = await BuildAsync("timeout", withOwner: false);

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .DidNotReceive()
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await twitch
            .DidNotReceive()
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AChannelThatIsNotOnboardedButOptedInWithALiveModerator_ActsInTheModeratorsName()
    {
        // Stoney, 2026-11-05: a channel with no owner token on file still gets automated protection —
        // signed as whichever signed-in moderator is actually live on its chat right now. Stoney,
        // 2026-11-18: only once the streamer's yes is on record for that moderator.
        Guid liveModerator = Guid.Parse("0192d000-0000-7000-8000-0000000000a9");
        (AutoModerationHandler handler, IModerationService moderation, _) = await BuildAsync(
            "timeout",
            durationSeconds: 300,
            withOwner: false,
            liveModerators:
            [
                new ModeratorChatReaderStatus(
                    "700777",
                    ModeratorChatReaderState.Reading,
                    liveModerator,
                    null
                ),
            ],
            optedInModerator: liveModerator
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                liveModerator,
                OffenderTwitchId,
                300,
                "links are not allowed here",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("timeout")]
    [InlineData("ban")]
    public async Task UnderAModeratorsOwnSpamYes_AnAutomodRuleDoesNothing(string action)
    {
        // "Remove spam in my name" covers spam the bot is sure of, never the channel's automod rules.
        Guid liveModerator = Guid.Parse("0192d000-0000-7000-8000-0000000000a9");
        (
            AutoModerationHandler handler,
            IModerationService moderation,
            ITwitchModerationApi twitch
        ) = await BuildAsync(
            action,
            durationSeconds: 300,
            withOwner: false,
            liveModerators:
            [
                new ModeratorChatReaderStatus(
                    "700777",
                    ModeratorChatReaderState.Reading,
                    liveModerator,
                    null
                ),
            ],
            ownYesModerator: liveModerator
        );

        await handler.HandleAsync(LinkMessage(), CancellationToken.None);

        await moderation
            .DidNotReceiveWithAnyArgs()
            .TimeoutAsync(default!, default, default!, default);
        await moderation.DidNotReceiveWithAnyArgs().BanAsync(default!, default, default!);
        await twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!, default);
    }
}
