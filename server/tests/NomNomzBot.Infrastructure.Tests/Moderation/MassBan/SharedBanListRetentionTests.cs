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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// The privacy policy says a shared ban list goes 90 days after it ended. What still waits or works stays, and an
/// account that a moderator freed by hand stays free after the list is gone.
/// </summary>
public sealed class SharedBanListRetentionTests
{
    private const string Channel = "5001";
    private const string Lifted = "1001";
    private const string Other = "1002";

    [Theory]
    [InlineData(89, 1)]
    [InlineData(91, 0)]
    public async Task A_finished_list_goes_with_its_accounts_after_ninety_days(
        int daysLater,
        int kept
    )
    {
        MassBanTestWorld world = new();
        await AddListAsync(world, completed: true, processed: true);

        world.Clock.Advance(TimeSpan.FromDays(daysLater));
        int deleted = await TrimAsync(world);

        deleted.Should().Be(1 - kept);
        (await world.Db.MassBanBatches.CountAsync()).Should().Be(kept);
        (await world.Db.Set<MassBanBatchTarget>().CountAsync()).Should().Be(kept);
    }

    [Fact]
    public async Task A_list_of_a_channel_that_never_joined_the_bot_goes_as_well()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("9001", "stoney");
        world.UnservedChannel(Channel, "unserved");
        world.ModeratorOptIn(Channel, "unserved");
        await RunListAsync(world);
        (await ListsOfChannelAsync(world)).Should().Be(1);

        world.Clock.Advance(TimeSpan.FromDays(91));
        await TrimAsync(world);

        (await ListsOfChannelAsync(world)).Should().Be(0);
        (await RememberedAsync(world)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_declined_list_goes_although_its_accounts_were_never_processed()
    {
        MassBanTestWorld world = new();
        await AddListAsync(
            world,
            completed: false,
            processed: false,
            list => list.DeclinedAt = list.RequestedAt
        );

        world.Clock.Advance(TimeSpan.FromDays(91));

        (await TrimAsync(world)).Should().Be(1);
    }

    [Theory]
    [InlineData(89, 1)]
    [InlineData(91, 0)]
    public async Task A_list_that_never_ran_goes_ninety_days_after_it_was_asked_for(
        int days,
        int listsLeft
    )
    {
        MassBanTestWorld world = new();
        await AddListAsync(world, completed: false, processed: false);

        world.Clock.Advance(TimeSpan.FromDays(days));
        await TrimAsync(world);

        (await world.Db.MassBanBatches.CountAsync()).Should().Be(listsLeft);
    }

    [Fact]
    public async Task A_list_that_is_being_taken_back_stays_until_that_is_done()
    {
        MassBanTestWorld world = new();
        await AddListAsync(
            world,
            completed: true,
            processed: true,
            list => list.Targets[0].NextAttemptAt = list.RequestedAt.AddDays(91)
        );
        world.Clock.Advance(TimeSpan.FromDays(91));

        (await TrimAsync(world)).Should().Be(0);

        MassBanBatchTarget target = await world.Db.Set<MassBanBatchTarget>().SingleAsync();
        target.Banned = false;
        target.NextAttemptAt = null;
        await world.Db.SaveChangesAsync();

        (await TrimAsync(world)).Should().Be(1);
    }

    [Fact]
    public async Task An_account_freed_by_hand_stays_free_after_its_list_is_gone()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("9001", "stoney");
        Guid channelId = world.ServedChannel(Channel, "opted_in");
        await RunListAsync(world);
        await new MassBanRestrictionLiftedHandler(world.Db).HandleAsync(
            new SuspiciousUserUpdatedEvent
            {
                BroadcasterId = channelId,
                UserId = Lifted,
                UserDisplayName = "Lifted",
                UserLogin = "lifted",
                ModeratorId = "8001",
                ModeratorDisplayName = "Mod",
                LowTrustStatus = "none",
            }
        );

        world.Clock.Advance(TimeSpan.FromDays(91));
        await TrimAsync(world);

        (await ListsOfChannelAsync(world)).Should().Be(0);
        Record memory = (await RememberedAsync(world)).Should().ContainSingle().Subject;
        memory.BroadcasterId.Should().Be(channelId);
        memory.UserId.Should().Be(Lifted);
        memory.Data.Should().Be("{}", "the memory holds the id and nothing else");

        world.Moderation.ClearReceivedCalls();
        await RunListAsync(world);
        await RestrictCallsAsync(world, Lifted, times: 0);
        await RestrictCallsAsync(world, Other, times: 1);

        // The second list holds the mark too; its end must not write the memory twice.
        world.Clock.Advance(TimeSpan.FromDays(91));
        await TrimAsync(world);
        (await RememberedAsync(world)).Should().ContainSingle();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("active_monitoring")]
    public async Task An_account_freed_after_its_list_is_gone_stays_free_as_well(string lowered)
    {
        const string restrictedByHand = "1003";
        MassBanTestWorld world = new();
        world.OwnChannel("9001", "stoney");
        Guid channelId = world.ServedChannel(Channel, "opted_in");
        await RunListAsync(world);
        LowTrustStatusService flags = Flags(world);
        foreach (string userId in new[] { Lifted, restrictedByHand })
            await flags.ApplyAsync(channelId, userId, "restricted", banEvasionEvaluation: null);

        world.Clock.Advance(TimeSpan.FromDays(91));
        await TrimAsync(world);
        (await FromAListAsync(world)).Should().Equal(Lifted);
        foreach (string userId in new[] { Lifted, restrictedByHand })
            await flags.ApplyAsync(channelId, userId, lowered, banEvasionEvaluation: null);

        (await FromAListAsync(world)).Should().BeEmpty();
        (await RememberedAsync(world))
            .Select(record => (record.BroadcasterId, record.UserId))
            .Should()
            .Equal((channelId, Lifted));
        world.Moderation.ClearReceivedCalls();
        await RunListAsync(world);
        await RestrictCallsAsync(world, Lifted, times: 0);
        await RestrictCallsAsync(world, Other, times: 1);
    }

    [Fact]
    public async Task A_restriction_that_a_younger_list_still_holds_is_marked_only_when_that_list_goes()
    {
        MassBanTestWorld world = new();
        Guid channelId = world.ServedChannel(Channel, "opted_in");
        await Flags(world).ApplyAsync(channelId, Other, "restricted", banEvasionEvaluation: null);
        await AddListAsync(world, completed: true, processed: true);
        world.Clock.Advance(TimeSpan.FromDays(50));
        await AddListAsync(world, completed: true, processed: true);

        world.Clock.Advance(TimeSpan.FromDays(41));
        (await TrimAsync(world)).Should().Be(1);
        (await FromAListAsync(world)).Should().BeEmpty();

        world.Clock.Advance(TimeSpan.FromDays(50));
        (await TrimAsync(world)).Should().Be(1);
        (await FromAListAsync(world)).Should().Equal(Other);
    }

    [Fact]
    public async Task A_nuke_goes_with_its_restrict_legs_and_the_origin_channel_keeps_its_own_ban_record()
    {
        MassBanTestWorld world = new();
        Guid origin = world.OwnChannel("9001", "stoney");
        DateTime now = world.Clock.GetUtcNow().UtcDateTime;
        NetworkNukeBatch old = AddNuke(world, origin, now.AddDays(-91));
        NetworkNukeBatch recent = AddNuke(world, origin, now.AddDays(-89));
        await world.Db.SaveChangesAsync();
        world.Db.ChangeTracker.Clear();

        (await TrimAsync(world)).Should().Be(1);

        (await world.Db.NetworkNukeBatches.Select(nuke => nuke.Id).ToListAsync())
            .Should()
            .Equal(recent.Id);
        (await world.Db.Records.Select(record => record.Data).ToListAsync())
            .Should()
            .BeEquivalentTo(
                Leg(old.Id, "nuke"),
                Leg(recent.Id, "nuke"),
                Leg(recent.Id, "restrict")
            );
    }

    [Fact]
    public async Task A_pass_deletes_nothing_when_another_instance_holds_the_lease()
    {
        MassBanTestWorld world = new();
        await AddListAsync(world, completed: true, processed: true);
        world.Clock.Advance(TimeSpan.FromDays(91));

        (await TrimAsync(world, leaseIsFree: false)).Should().Be(0);
        (await world.Db.MassBanBatches.CountAsync()).Should().Be(1);
    }

    private static async Task<int> TrimAsync(MassBanTestWorld world, bool leaseIsFree = true)
    {
        IAsyncDisposable? lease = leaseIsFree switch
        {
            true => Substitute.For<IAsyncDisposable>(),
            false => null,
        };
        IRunOnceGuard guard = Substitute.For<IRunOnceGuard>();
        guard
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(lease);
        // An instance the container did not make stays open when the scope ends.
        await using ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(world.Db)
            .BuildServiceProvider();
        using SharedBanListRetentionWorker worker = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            guard,
            world.Clock,
            NullLogger<SharedBanListRetentionWorker>.Instance
        );
        int deleted = await worker.TrimOnceAsync(CancellationToken.None);
        world.Db.ChangeTracker.Clear();
        return deleted;
    }

    private static async Task AddListAsync(
        MassBanTestWorld world,
        bool completed,
        bool processed,
        Action<MassBanBatch>? change = null
    )
    {
        DateTime now = world.Clock.GetUtcNow().UtcDateTime;
        MassBanBatch list = new()
        {
            OperatorUserId = MassBanTestWorld.Operator,
            OperatorDisplayName = "Stoney",
            ChannelTwitchId = Channel,
            ChannelLogin = "opted_in",
            RequestedAt = now,
            Targets = [new() { TwitchUserId = Other, Banned = processed }],
        };
        if (completed)
            list.CompletedAt = now;
        if (processed)
            list.Targets[0].ProcessedAt = now;
        change?.Invoke(list);
        world.Db.MassBanBatches.Add(list);
        await world.Db.SaveChangesAsync();
        world.Db.ChangeTracker.Clear();
    }

    private static async Task RunListAsync(MassBanTestWorld world)
    {
        await world
            .Consent()
            .RequestAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                [new(Lifted, "storm"), new(Other, "storm")],
                new MassBanScope([], [])
            );
        for (int pass = 0; pass < 2; pass++)
            await world.Executor().RunAsync(maxBans: 50);
        world.Db.ChangeTracker.Clear();
    }

    private static Task<int> ListsOfChannelAsync(MassBanTestWorld world) =>
        world.Db.MassBanBatches.CountAsync(list => list.ChannelTwitchId == Channel);

    private static Task<List<Record>> RememberedAsync(MassBanTestWorld world) =>
        world
            .Db.Records.AsNoTracking()
            .Where(record => record.RecordType == MassBanLiftedAccounts.RecordType)
            .ToListAsync();

    private static LowTrustStatusService Flags(MassBanTestWorld world) =>
        new(world.Db, new RecordingEventBus(), world.Clock);

    private static Task<List<string>> FromAListAsync(MassBanTestWorld world) =>
        world
            .Db.ChannelLowTrustStatuses.AsNoTracking()
            .Where(flag => flag.PlacedBySharedList)
            .Select(flag => flag.TwitchUserId)
            .ToListAsync();

    private static NetworkNukeBatch AddNuke(MassBanTestWorld world, Guid origin, DateTime at)
    {
        NetworkNukeBatch nuke = new()
        {
            OriginBroadcasterId = origin,
            TargetTwitchUserId = Other,
            CreatedAt = at,
        };
        world.Db.NetworkNukeBatches.Add(nuke);
        foreach (string action in new[] { "nuke", "restrict" })
            world.Db.Records.Add(
                new Record
                {
                    BroadcasterId = origin,
                    RecordType = ModerationActionRecord.RecordType,
                    UserId = MassBanTestWorld.Operator.ToString(),
                    Data = Leg(nuke.Id, action),
                }
            );
        return nuke;
    }

    private static string Leg(Guid nukeId, string action) =>
        $$"""{"Action":"{{action}}","TargetUserId":"1002","NetworkNukeBatchId":"{{nukeId}}"}""";

    private static Task RestrictCallsAsync(MassBanTestWorld world, string userId, int times) =>
        world
            .Moderation.Received(times)
            .AddSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                Channel,
                userId,
                "RESTRICTED",
                Arg.Any<CancellationToken>()
            );
}
