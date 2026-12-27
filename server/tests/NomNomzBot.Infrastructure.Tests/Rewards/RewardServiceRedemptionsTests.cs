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
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Rewards;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// Proves <see cref="RewardService.ListRedemptionsAsync"/> serves the redemption queue read model: it filters to
/// the requested status (the pending lane is <c>unfulfilled</c>), orders newest-first, and projects each row to
/// the API DTO carrying the fields the Rewards page shows (reward title, viewer, cost, status). A null status
/// returns the whole queue.
/// </summary>
public sealed class RewardServiceRedemptionsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d701");

    private static RewardService Build(AuthDbContext db, IHeldTextService? heldText = null) =>
        new(
            db,
            Substitute.For<ITwitchChannelPointsApi>(),
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create(),
            heldText
        );

    private static Redemption Redeem(string id, string status, DateTime at) =>
        new()
        {
            BroadcasterId = Channel,
            RedemptionId = id,
            RewardId = "rw1",
            RewardTitle = "Spotify Song Request",
            UserId = "u1",
            UserDisplayName = "Stoney_Eagle",
            Cost = 50,
            UserInput = "a link",
            Status = status,
            RedeemedAt = at,
        };

    [Fact]
    public async Task Redemption_list_excludes_held_input_and_keeps_approved_input()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Redemption held = Redeem(
            "held",
            "unfulfilled",
            new(2026, 11, 4, 10, 0, 0, DateTimeKind.Utc)
        );
        held.UserInput = "held words";
        Redemption approved = Redeem(
            "approved",
            "unfulfilled",
            new(2026, 11, 4, 10, 1, 0, DateTimeKind.Utc)
        );
        approved.UserInput = "approved words";
        db.Redemptions.AddRange(held, approved);
        await db.SaveChangesAsync();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                Channel,
                "u1",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(call => call.ArgAt<string>(2) == "held words");

        Result<PagedList<RedemptionListItem>> result = await Build(db, heldText)
            .ListRedemptionsAsync(Channel.ToString(), null, new());

        result.Value.Items.Single(item => item.RedemptionId == "held").UserInput.Should().BeNull();
        result
            .Value.Items.Single(item => item.RedemptionId == "approved")
            .UserInput.Should()
            .Be("approved words");
    }

    [Fact]
    public async Task ListRedemptions_filters_to_the_requested_status_newest_first()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Redemptions.AddRange(
            Redeem("r1", "unfulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc)),
            Redeem("r2", "fulfilled", new(2025, 8, 2, 0, 0, 0, DateTimeKind.Utc)),
            Redeem("r3", "unfulfilled", new(2025, 8, 3, 0, 0, 0, DateTimeKind.Utc))
        );
        await db.SaveChangesAsync();

        Result<PagedList<RedemptionListItem>> result = await Build(db)
            .ListRedemptionsAsync(Channel.ToString(), "unfulfilled", new());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TotalCount.Should().Be(2); // only the two unfulfilled, not the fulfilled one
        result.Value.Items.Select(i => i.RedemptionId).Should().ContainInOrder("r3", "r1"); // newest RedeemedAt first
        result.Value.Items.Should().OnlyContain(i => i.Status == "unfulfilled");
        result.Value.Items[0].RewardTitle.Should().Be("Spotify Song Request");
        result.Value.Items[0].UserDisplayName.Should().Be("Stoney_Eagle");
        result.Value.Items[0].Cost.Should().Be(50);
    }

    [Fact]
    public async Task ListRedemptions_enriches_the_redeemer_with_their_avatar_when_the_user_row_exists()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Guid.Parse("0192a000-0000-7000-8000-00000000f001"),
                TwitchUserId = "u1",
                Username = "stoney_eagle",
                UsernameNormalized = "stoney_eagle",
                DisplayName = "Stoney_Eagle",
                ProfileImageUrl = "https://static-cdn.jtvnw.net/avatar.png",
            }
        );
        db.Redemptions.Add(Redeem("r1", "unfulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc)));
        await db.SaveChangesAsync();

        Result<PagedList<RedemptionListItem>> result = await Build(db)
            .ListRedemptionsAsync(Channel.ToString(), "unfulfilled", new());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Items[0].UserAvatarUrl.Should().Be("https://static-cdn.jtvnw.net/avatar.png");
    }

    [Fact]
    public async Task ListRedemptions_never_gives_a_kick_redeemer_the_twitch_person_with_the_same_number()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Guid.Parse("0192a000-0000-7000-8000-00000000f002"),
                TwitchUserId = "u1",
                Username = "twitch_person",
                UsernameNormalized = "twitch_person",
                DisplayName = "Twitch_Person",
                ProfileImageUrl = "https://static-cdn.jtvnw.net/avatar.png",
            }
        );
        Redemption onKick = Redeem("r1", "fulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc));
        onKick.Provider = AuthEnums.Platform.Kick;
        db.Redemptions.Add(onKick);
        await db.SaveChangesAsync();

        Result<PagedList<RedemptionListItem>> result = await Build(db)
            .ListRedemptionsAsync(Channel.ToString(), null, new());

        RedemptionListItem item = result.Value.Items.Single();
        item.Platform.Should().Be(AuthEnums.Platform.Kick);
        item.UserAvatarUrl.Should().BeNull();
    }

    [Fact]
    public async Task ListRedemptions_without_a_status_returns_the_whole_queue()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Redemptions.AddRange(
            Redeem("r1", "unfulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc)),
            Redeem("r2", "fulfilled", new(2025, 8, 2, 0, 0, 0, DateTimeKind.Utc))
        );
        await db.SaveChangesAsync();

        Result<PagedList<RedemptionListItem>> result = await Build(db)
            .ListRedemptionsAsync(Channel.ToString(), status: null, new());

        result.Value.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task ListRedemptions_rejects_a_non_guid_channel_id()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();

        Result<PagedList<RedemptionListItem>> result = await Build(db)
            .ListRedemptionsAsync("not-a-guid", null, new());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task SetRedemptionStatus_fulfils_via_helix_and_marks_the_local_row_fulfilled()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Redemptions.Add(
            Redeem("redeem-1", "unfulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc))
        );
        await db.SaveChangesAsync();

        ITwitchChannelPointsApi points = Substitute.For<ITwitchChannelPointsApi>();
        points
            .UpdateRedemptionStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<UpdateRedemptionStatusRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchCustomRewardRedemption>>([]));
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-1",
            "FULFILLED"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // Helix is addressed by the row's reward id + the redemption id, with the FULFILLED status.
        await points
            .Received(1)
            .UpdateRedemptionStatusAsync(
                Channel,
                "rw1",
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == "redeem-1"),
                Arg.Is<UpdateRedemptionStatusRequest>(r => r.Status == "FULFILLED"),
                Arg.Any<CancellationToken>()
            );
        // The local queue row reflects the new status immediately (optimistic; the EventSub fold confirms it).
        db.Redemptions.Single().Status.Should().Be("fulfilled");
    }

    [Fact]
    public async Task SetRedemptionStatus_returns_not_found_for_an_unknown_redemption()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        RewardService sut = new(
            db,
            Substitute.For<ITwitchChannelPointsApi>(),
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(Channel.ToString(), "nope", "FULFILLED");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    private static ITwitchChannelPointsApi HelixAccepting()
    {
        ITwitchChannelPointsApi points = Substitute.For<ITwitchChannelPointsApi>();
        points
            .UpdateRedemptionStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<UpdateRedemptionStatusRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchCustomRewardRedemption>>([]));
        return points;
    }

    [Theory]
    [InlineData("FULFILLED")]
    [InlineData("CANCELED")]
    public async Task SetRedemptionStatus_with_no_row_yet_uses_the_supplied_reward_id(string status)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ITwitchChannelPointsApi points = HelixAccepting();
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-new",
            status,
            rewardId: "rw-live"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await points
            .Received(1)
            .UpdateRedemptionStatusAsync(
                Channel,
                "rw-live",
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == "redeem-new"),
                Arg.Is<UpdateRedemptionStatusRequest>(r => r.Status == status),
                Arg.Any<CancellationToken>()
            );
        // No row is invented locally: the EventSub redemption.update folds the status through the projection.
        db.Redemptions.Should().BeEmpty();
    }

    /// <summary>The transport refuses a Twitch write that names no reason, so auto accept and refunds need one.</summary>
    [Fact]
    public async Task SetRedemptionStatus_names_its_own_reason_when_the_caller_has_none()
    {
        OutboundSanction? seen = await SanctionSeenByTwitchAsync(callerReason: null);

        seen.Should().Be(OutboundSanction.ChannelConfiguration("rewards:redemption_status"));
        new OutboundSanctionAccessor().Current.Should().BeNull();
    }

    [Fact]
    public async Task SetRedemptionStatus_keeps_the_reason_of_the_person_who_asked()
    {
        OutboundSanction asked = OutboundSanction.UserAction("rewards:redemption:write", Channel);

        OutboundSanction? seen = await SanctionSeenByTwitchAsync(asked);

        seen.Should().Be(asked);
    }

    private static async Task<OutboundSanction?> SanctionSeenByTwitchAsync(
        OutboundSanction? callerReason
    )
    {
        OutboundSanctionAccessor sanctions = new();
        OutboundSanction? seen = null;
        ITwitchChannelPointsApi points = Substitute.For<ITwitchChannelPointsApi>();
        points
            .UpdateRedemptionStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<UpdateRedemptionStatusRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
            {
                seen = sanctions.Current;
                return Result.Success<IReadOnlyList<TwitchCustomRewardRedemption>>([]);
            });
        RewardService sut = new(
            AuthTestBuilder.NewContext(),
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create(),
            sanctions: sanctions
        );

        using IDisposable? scope = callerReason is null ? null : sanctions.Begin(callerReason);
        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-new",
            "FULFILLED",
            rewardId: "rw-live"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return seen;
    }

    [Fact]
    public async Task SetRedemptionStatus_with_a_row_prefers_the_row_reward_id_over_the_supplied_one()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Redemptions.Add(
            Redeem("redeem-1", "unfulfilled", new(2025, 8, 1, 0, 0, 0, DateTimeKind.Utc))
        );
        await db.SaveChangesAsync();
        ITwitchChannelPointsApi points = HelixAccepting();
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-1",
            "FULFILLED",
            rewardId: "rw-other"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await points
            .Received(1)
            .UpdateRedemptionStatusAsync(
                Channel,
                "rw1",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<UpdateRedemptionStatusRequest>(),
                Arg.Any<CancellationToken>()
            );
        db.Redemptions.Single().Status.Should().Be("fulfilled");
    }

    [Fact]
    public async Task SetRedemptionStatus_with_no_row_and_no_reward_id_never_reaches_helix()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ITwitchChannelPointsApi points = HelixAccepting();
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "nope",
            "FULFILLED",
            rewardId: null
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
        await points
            .DidNotReceiveWithAnyArgs()
            .UpdateRedemptionStatusAsync(default, default!, default!, default!);
    }

    private static long _journalPosition;

    private static EventJournal RedeemedJournalRow(
        Guid channel,
        string redemptionId,
        string rewardId
    )
    {
        DateTime at = new(2026, 10, 13, 17, 0, 0, DateTimeKind.Utc);
        return new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = channel,
            StreamPosition = Interlocked.Increment(ref _journalPosition),
            EventType = "RewardRedeemedEvent",
            EventVersion = 1,
            Source = "eventsub",
            Payload = JsonConvert.SerializeObject(
                new Dictionary<string, object>
                {
                    ["RewardId"] = rewardId,
                    ["RewardTitle"] = "Hydrate",
                    ["RedemptionId"] = redemptionId,
                    ["UserId"] = "u1",
                    ["UserDisplayName"] = "Viewer",
                    ["Cost"] = 100,
                }
            ),
            PayloadIsEncrypted = false,
            Metadata = "{}",
            OccurredAt = at,
            RecordedAt = at,
        };
    }

    [Theory]
    [InlineData("FULFILLED")]
    [InlineData("CANCELED")]
    public async Task SetRedemptionStatus_with_no_row_and_no_reward_id_resolves_the_reward_from_the_journal(
        string status
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.EventJournals.Add(RedeemedJournalRow(Channel, "redeem-j", "rw-journal"));
        await db.SaveChangesAsync();
        ITwitchChannelPointsApi points = HelixAccepting();
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-j",
            status,
            rewardId: null
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await points
            .Received(1)
            .UpdateRedemptionStatusAsync(
                Channel,
                "rw-journal",
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == "redeem-j"),
                Arg.Is<UpdateRedemptionStatusRequest>(r => r.Status == status),
                Arg.Any<CancellationToken>()
            );
        db.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task SetRedemptionStatus_never_resolves_a_reward_from_another_channels_journal_entry()
    {
        Guid otherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000d702");
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.EventJournals.Add(RedeemedJournalRow(otherChannel, "redeem-j", "rw-other-channel"));
        await db.SaveChangesAsync();
        ITwitchChannelPointsApi points = HelixAccepting();
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            RewardServiceTestProvider.Create()
        );

        Result result = await sut.SetRedemptionStatusAsync(
            Channel.ToString(),
            "redeem-j",
            "CANCELED",
            rewardId: null
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
        await points
            .DidNotReceiveWithAnyArgs()
            .UpdateRedemptionStatusAsync(default, default!, default!, default!);
    }
}
