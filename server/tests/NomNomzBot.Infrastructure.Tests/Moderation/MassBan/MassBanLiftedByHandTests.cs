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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-221: a moderator who lifts the restriction a shared ban list put on someone decides for that channel. The
/// next list restricts the others there, and leaves that person free.
/// </summary>
public sealed class MassBanLiftedByHandTests
{
    private const string Channel = "5001";
    private const string Lifted = "1001";
    private const string Other = "1002";

    [Fact]
    public async Task A_restriction_lifted_by_hand_is_not_put_back_by_the_next_list()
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
        world.Moderation.ClearReceivedCalls();
        world.Clock.Advance(TimeSpan.FromHours(1));
        await RunListAsync(world);

        await RestrictCallsAsync(world, Lifted, times: 0);
        await RestrictCallsAsync(world, Other, times: 1);
        MassBanBatch second = await world
            .Db.MassBanBatches.Include(batch => batch.Targets)
            .Where(batch => batch.ChannelTwitchId == Channel)
            .OrderByDescending(batch => batch.RequestedAt)
            .FirstAsync();
        second.CompletedAt.Should().NotBeNull();
        second.Targets.Single(target => target.TwitchUserId == Lifted).Banned.Should().BeFalse();
        second.Targets.Single(target => target.TwitchUserId == Other).Banned.Should().BeTrue();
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
    }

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
