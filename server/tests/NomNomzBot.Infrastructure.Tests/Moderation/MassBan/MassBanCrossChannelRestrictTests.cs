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
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-MOD-06 (spec moderation.md, Stoney 2026-12-12): a mass ban bans only in the moderator's own channel. In any
/// other channel it restricts the account (Twitch suspicious status RESTRICTED), and only where the streamer opted
/// in. An attacked channel without opt-in gets nothing.
/// </summary>
public sealed class MassBanCrossChannelRestrictTests
{
    private const string Restricted = "RESTRICTED";

    private static readonly MassBanTarget[] Targets = [new("1001", "storm"), new("1002", "storm")];

    private static async Task QueueAndRunAsync(MassBanTestWorld world)
    {
        (
            await world
                .Consent()
                .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, new([], []))
        )
            .IsSuccess.Should()
            .BeTrue();
        for (int pass = 0; pass < 4; pass++)
            await world.Executor().RunAsync(maxBans: 50);
    }

    [Fact]
    public async Task An_opted_in_other_channel_gets_a_restrict_and_never_a_ban_while_the_own_channel_bans()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("o1", "opted_in", accepts: true);

        await QueueAndRunAsync(world);

        foreach (MassBanTarget target in Targets)
        {
            await world
                .Moderation.Received(1)
                .AddSuspiciousStatusAsOperatorAsync(
                    MassBanTestWorld.Operator,
                    "o1",
                    target.TwitchUserId,
                    Restricted,
                    Arg.Any<CancellationToken>()
                );
            await world
                .Moderation.Received(1)
                .BanAsOperatorAsync(
                    MassBanTestWorld.Operator,
                    "own1",
                    target.TwitchUserId,
                    "storm",
                    Arg.Any<CancellationToken>()
                );
        }
        await world
            .Moderation.DidNotReceive()
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                "o1",
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.DidNotReceive()
            .AddSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                "own1",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        List<MassBanBatch> batches = await world
            .Db.MassBanBatches.Include(b => b.Targets)
            .ToListAsync();
        batches.Should().OnlyContain(b => b.CompletedAt != null);
        batches.SelectMany(b => b.Targets).Should().OnlyContain(t => t.Error == null);
        batches.Single(b => b.ChannelTwitchId == "own1").Action.Should().Be(MassBanAction.Ban);
        batches.Single(b => b.ChannelTwitchId == "o1").Action.Should().Be(MassBanAction.Restrict);
        batches
            .Single(b => b.ChannelTwitchId == "own1")
            .Targets.Should()
            .OnlyContain(t => t.Reason == "storm");
        batches
            .Single(b => b.ChannelTwitchId == "o1")
            .Targets.Should()
            .OnlyContain(t => t.Reason == "", "only the own channel keeps the reason");
    }

    [Fact]
    public async Task An_attacked_channel_without_opt_in_gets_no_restrict_and_no_ban()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        Guid attacked = world.ServedChannel("a1", "attacked_no_optin", accepts: false);
        world.OpenLockdown(attacked);

        await QueueAndRunAsync(world);

        (await world.Db.MassBanBatches.AnyAsync(b => b.ChannelTwitchId == "a1"))
            .Should()
            .BeFalse("the streamer never opted in");
        await world
            .Moderation.DidNotReceive()
            .AddSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                "a1",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.DidNotReceive()
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                "a1",
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_channel_where_twitch_does_not_list_the_moderator_gets_nothing_even_when_its_owner_opted_in()
    {
        // The owner-token leg is gone: a mass ban never acts with a streamer's own token.
        MassBanTestWorld world = new();
        world.OperatorIsPlatformPrincipal();
        world.OwnChannel("own1", "stoney");
        Guid viaOwner = world.OwnerOptedInChannelWithoutTwitchMod(
            "r1",
            "on_roster",
            onRoster: true
        );

        await QueueAndRunAsync(world);

        List<MassBanBatch> batches = await world.Db.MassBanBatches.ToListAsync();
        batches.Select(b => b.ChannelTwitchId).Should().Equal("own1");
        await world
            .Moderation.DidNotReceive()
            .AddSuspiciousStatusAsync(
                viaOwner,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.DidNotReceive()
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.DidNotReceive()
            .AddSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                "r1",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }
}
