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
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the SuperMod platform nuke (moderation.md §3.4, J.2a): the fan-out bans on each channel's OWN
/// token and only where the ACTOR holds SuperMod+ (per-channel in-service re-check); every successful leg
/// is a provenance record carrying the batch id; a failed leg marks the batch partial without blocking the
/// rest; the one-shot revert unbans exactly the recorded legs; and the confirmation + floor guardrails
/// refuse with nothing persisted.
/// </summary>
public sealed class NetworkNukeServiceTests
{
    private static readonly Guid Origin = Guid.Parse("0192a000-0000-7000-8000-00000000cc01");
    private static readonly Guid OtherMine = Guid.Parse("0192a000-0000-7000-8000-00000000cc02");
    private static readonly Guid NotMine = Guid.Parse("0192a000-0000-7000-8000-00000000cc03");
    private static readonly Guid Actor = Guid.Parse("0192a000-0000-7000-8000-00000000cc04");
    private static readonly DateTimeOffset Now = new(2026, 7, 17, 5, 0, 0, TimeSpan.Zero);

    private static (
        NetworkNukeService Sut,
        ModerationServiceTestDbContext Db,
        ITwitchModerationApi Twitch,
        RecordingEventBus Bus
    ) Build()
    {
        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        // The actor is SuperMod on Origin + OtherMine, only Moderator on NotMine.
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(Actor, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(call.ArgAt<Guid>(1) == NotMine ? 10 : 20));
        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();
        twitch
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchBanResult("b", "b", "troll-42", DateTimeOffset.UnixEpoch, null)
                )
            );
        twitch
            .UnbanUserAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        RecordingEventBus bus = new();
        MassBanChannelPlanner planner = NoModeratedChannelsPlanner(db);
        FakeTimeProvider clock = new(Now);
        NetworkNukeService sut = new(
            db,
            roles,
            twitch,
            bus,
            new DistributedCacheService(
                new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
                NullLogger<DistributedCacheService>.Instance
            ),
            planner,
            new StandingRestriction(
                db,
                twitch,
                planner,
                new LowTrustStatusService(db, new RecordingEventBus(), clock)
            ),
            clock,
            NullLogger<NetworkNukeService>.Instance
        );
        return (sut, db, twitch, bus);
    }

    // The actor moderates no other channel on Twitch, so the nuke has no restrict leg here.
    internal static MassBanChannelPlanner NoModeratedChannelsPlanner(IApplicationDbContext db)
    {
        IOperatorModeratedChannelResolver channels =
            Substitute.For<IOperatorModeratedChannelResolver>();
        channels
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchModeratedChannel>>([]));
        ITwitchStreamsApi streams = Substitute.For<ITwitchStreamsApi>();
        return new(
            channels,
            Substitute.For<IChannelAccessService>(),
            new MassBanLiveChannels(streams),
            db,
            Substitute.For<ITwitchTokenResolver>(),
            new FakeTimeProvider(Now)
        );
    }

    private static async Task SeedChannelsAsync(ModerationServiceTestDbContext db)
    {
        foreach (
            (Guid id, string name) in new[]
            {
                (Origin, "origin_chan"),
                (OtherMine, "other_mine"),
                (NotMine, "not_mine"),
            }
        )
            db.Channels.Add(
                new()
                {
                    Id = id,
                    OwnerUserId = Guid.NewGuid(),
                    TwitchChannelId = name,
                    Name = name,
                    NameNormalized = name,
                    IsOnboarded = true,
                }
            );
        await db.SaveChangesAsync();
    }

    private static NetworkNukeRequest Req(Guid confirmationId) =>
        new()
        {
            TargetTwitchUserId = "troll-42",
            Reason = "bot raid",
            ConfirmationId = confirmationId,
        };

    // The server-issued confirmation the actor gets from the confirm step, then a request carrying it.
    private static async Task<NetworkNukeRequest> ConfirmedReq(
        NetworkNukeService sut,
        Guid origin,
        string target = "troll-42"
    )
    {
        Result<NetworkNukeConfirmationDto> confirmation = await sut.ConfirmAsync(
            origin,
            Actor,
            new() { TargetTwitchUserId = target }
        );
        confirmation.IsSuccess.Should().BeTrue(confirmation.ErrorMessage);
        return Req(confirmation.Value.ConfirmationId);
    }

    [Theory]
    [InlineData(true, "CANNOT_MODERATE_BROADCASTER")]
    [InlineData(false, "CANNOT_MODERATE_BOT")]
    public async Task A_nuke_of_the_streamer_or_the_bot_is_refused_and_records_nothing(
        bool streamer,
        string code
    )
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            RecordingEventBus bus
        ) = Build();
        await SeedChannelsAsync(db);
        string target = streamer ? "origin_chan" : "bot-1";
        db.BotAccounts.Add(
            new()
            {
                IdentityType = "platform",
                Platform = "twitch",
                BotUserId = "bot-1",
                BotUsername = "nomnomz",
            }
        );
        await db.SaveChangesAsync();

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(
            Origin,
            Actor,
            new()
            {
                TargetTwitchUserId = target,
                Reason = "bot raid",
                ConfirmationId = (
                    await sut.ConfirmAsync(Origin, Actor, new() { TargetTwitchUserId = target })
                )
                    .Value
                    .ConfirmationId,
            }
        );

        result.ErrorCode.Should().Be(code);
        (await db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await db.Records.CountAsync()).Should().Be(0);
        bus.Published.OfType<NetworkNukeExecutedEvent>().Should().BeEmpty();
        twitch.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_nuke_without_a_server_issued_confirmation_is_refused_and_bans_nobody()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            RecordingEventBus bus
        ) = Build();
        await SeedChannelsAsync(db);

        // A made-up id: the client cannot confirm on its own.
        Result<NetworkNukeBatchDto> forged = await sut.NukeAsync(
            Origin,
            Actor,
            Req(Guid.NewGuid())
        );
        // A real confirmation, but for another channel and for another target.
        Result<NetworkNukeBatchDto> otherChannel = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, OtherMine)
        );
        Result<NetworkNukeBatchDto> otherTarget = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin, "someone-else")
        );

        forged.ErrorCode.Should().Be("VALIDATION_FAILED");
        otherChannel.ErrorCode.Should().Be("VALIDATION_FAILED");
        otherTarget.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await db.Records.CountAsync()).Should().Be(0);
        bus.Published.OfType<NetworkNukeExecutedEvent>().Should().BeEmpty();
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
    public async Task A_confirmation_states_the_origin_channel_count_and_runs_once_in_the_origin_only()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            _
        ) = Build();
        await SeedChannelsAsync(db);

        Result<NetworkNukeConfirmationDto> confirmation = await sut.ConfirmAsync(
            Origin,
            Actor,
            new() { TargetTwitchUserId = "troll-42" }
        );
        confirmation.IsSuccess.Should().BeTrue(confirmation.ErrorMessage);
        confirmation.Value.ChannelCount.Should().Be(1, "the nuke reaches the origin only");
        confirmation.Value.TargetTwitchUserId.Should().Be("troll-42");
        confirmation.Value.ExpiresAt.Should().BeAfter(Now.UtcDateTime);

        Result<NetworkNukeBatchDto> first = await sut.NukeAsync(
            Origin,
            Actor,
            Req(confirmation.Value.ConfirmationId)
        );
        Result<NetworkNukeBatchDto> replay = await sut.NukeAsync(
            Origin,
            Actor,
            Req(confirmation.Value.ConfirmationId)
        );

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        replay.ErrorCode.Should().Be("VALIDATION_FAILED", "a confirmation is spent by one nuke");
        (await db.NetworkNukeBatches.SingleAsync()).OriginBroadcasterId.Should().Be(Origin);
        await twitch
            .Received(1)
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(Origin, "troll-42", "bot raid", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Nuke_bans_only_in_the_origin_channel_and_records_that_one_leg()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            RecordingEventBus bus
        ) = Build();
        await SeedChannelsAsync(db);

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ChannelCount.Should().Be(1, "only the origin channel is banned");
        result.Value.Status.Should().Be("active");

        // Exactly one ban call in total, in the origin channel; no other channel is touched.
        await twitch
            .Received(1)
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(Origin, "troll-42", "bot raid", Arg.Any<CancellationToken>());

        // One provenance record per leg, carrying the batch id + network_nuke origin.
        List<RecordEntity> legs = await db
            .Records.Where(r => r.RecordType == "moderation_action")
            .ToListAsync();
        legs.Should().HaveCount(1);
        legs.Select(l => l.BroadcasterId).Should().BeEquivalentTo([Origin]);
        legs.Should()
            .OnlyContain(l =>
                l.Data.Contains(result.Value.Id.ToString())
                && l.Data.Contains("\"Origin\":\"network_nuke\"")
            );

        bus.Published.OfType<NetworkNukeExecutedEvent>().Single().ChannelCount.Should().Be(1);
    }

    // ─── S013: the batch itself carries its Reason + MatchTerm, and the affected user's display name ─────────

    [Fact]
    public async Task Nuke_RecordsReasonAndMatchTermOnTheBatchAndResolvesTheTargetsDisplayName()
    {
        (NetworkNukeService sut, ModerationServiceTestDbContext db, _, _) = Build();
        await SeedChannelsAsync(db);
        db.Users.Add(
            new()
            {
                Id = Guid.NewGuid(),
                TwitchUserId = "troll-42",
                Username = "troll42",
                UsernameNormalized = "troll42",
                DisplayName = "Troll_42",
            }
        );
        await db.SaveChangesAsync();

        NetworkNukeRequest request = (await ConfirmedReq(sut, Origin)) with
        {
            MatchTerm = "free v-bucks",
        };

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(Origin, Actor, request);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // The batch DTO — not just each leg's own JSON blob — carries the reason and the match term, and the
        // affected user is identified by DISPLAY NAME rather than a bare Twitch id.
        result.Value.Reason.Should().Be("bot raid");
        result.Value.MatchTerm.Should().Be("free v-bucks");
        result.Value.TargetDisplayName.Should().Be("Troll_42");

        NetworkNukeBatch persisted = await db.NetworkNukeBatches.SingleAsync(b =>
            b.Id == result.Value.Id
        );
        persisted.Reason.Should().Be("bot raid");
        persisted.TargetDisplayName.Should().Be("Troll_42");
    }

    [Fact]
    public async Task Nuke_WhenTheTargetIsUnknownLocally_LeavesTargetDisplayNameNull()
    {
        (NetworkNukeService sut, ModerationServiceTestDbContext db, _, _) = Build();
        await SeedChannelsAsync(db);

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TargetDisplayName.Should().BeNull();
    }

    [Fact]
    public async Task A_failed_leg_marks_the_batch_partial_and_records_nothing_for_it()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            _
        ) = Build();
        await SeedChannelsAsync(db);
        twitch
            .BanUserAsync(
                Origin,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchBanResult>("dead token", "TOKEN_EXPIRED"));

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin)
        );

        result.Value.Status.Should().Be("partial");
        result.Value.ChannelCount.Should().Be(0, "the origin leg failed");
        (await db.Records.CountAsync(r => r.BroadcasterId == Origin)).Should().Be(0);
    }

    [Fact]
    public async Task Revert_unbans_exactly_the_recorded_legs_and_double_revert_is_refused()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            _
        ) = Build();
        await SeedChannelsAsync(db);
        Result<NetworkNukeBatchDto> nuked = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin)
        );

        Result<NetworkNukeBatchDto> reverted = await sut.RevertAsync(Actor, nuked.Value.Id);

        reverted.IsSuccess.Should().BeTrue(reverted.ErrorMessage);
        reverted.Value.Status.Should().Be("reverted");
        reverted.Value.RevertedByUserId.Should().Be(Actor);
        reverted.Value.RevertedAt.Should().Be(Now.UtcDateTime);
        await twitch.Received(1).UnbanUserAsync(Origin, "troll-42", Arg.Any<CancellationToken>());
        await twitch
            .Received(1)
            .UnbanUserAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        (await sut.RevertAsync(Actor, nuked.Value.Id)).ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task Below_the_floor_the_server_issues_no_confirmation_and_no_nuke_runs()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            _
        ) = Build();
        await SeedChannelsAsync(db);

        // Initiated FROM a channel where the actor is only Moderator → refused outright.
        (await sut.ConfirmAsync(NotMine, Actor, new() { TargetTwitchUserId = "troll-42" }))
            .ErrorCode.Should()
            .Be("FORBIDDEN");
        (await sut.NukeAsync(NotMine, Actor, Req(Guid.NewGuid())))
            .ErrorCode.Should()
            .Be("FORBIDDEN");

        (await db.NetworkNukeBatches.CountAsync())
            .Should()
            .Be(0, "no guardrail miss persists a batch");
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
    public async Task ListBatches_is_scoped_to_the_origin_channel_newest_first()
    {
        (NetworkNukeService sut, ModerationServiceTestDbContext db, _, _) = Build();
        await SeedChannelsAsync(db);
        await sut.NukeAsync(Origin, Actor, await ConfirmedReq(sut, Origin));
        await sut.NukeAsync(OtherMine, Actor, await ConfirmedReq(sut, OtherMine));

        Result<PagedList<NetworkNukeBatchDto>> list = await sut.ListBatchesAsync(
            Origin,
            new(1, 10)
        );

        list.Value.Items.Should().ContainSingle();
        list.Value.Items[0].OriginBroadcasterId.Should().Be(Origin);
    }

    [Fact]
    public async Task Nuke_skips_every_other_channel_by_design_stays_active_and_audits_the_ban_with_the_actor()
    {
        (
            NetworkNukeService sut,
            ModerationServiceTestDbContext db,
            ITwitchModerationApi twitch,
            RecordingEventBus _
        ) = Build();
        await SeedChannelsAsync(db);
        for (int i = 0; i < 147; i++)
            db.Channels.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    OwnerUserId = Guid.NewGuid(),
                    TwitchChannelId = $"bulk_{i}",
                    Name = $"bulk_{i}",
                    NameNormalized = $"bulk_{i}",
                    IsOnboarded = true,
                }
            );
        await db.SaveChangesAsync();

        Result<NetworkNukeBatchDto> result = await sut.NukeAsync(
            Origin,
            Actor,
            await ConfirmedReq(sut, Origin)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ChannelCount.Should().Be(1, "the origin is the only channel banned");
        result
            .Value.Status.Should()
            .Be("active", "channels skipped by design never make the batch partial");
        await twitch
            .Received(1)
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(Origin, "troll-42", "bot raid", Arg.Any<CancellationToken>());

        List<RecordEntity> rows = await db
            .Records.Where(r => r.RecordType == "moderation_action")
            .ToListAsync();
        rows.Should().ContainSingle().Which.BroadcasterId.Should().Be(Origin);
        rows.Should().OnlyContain(r => r.UserId == Actor.ToString());
    }
}
