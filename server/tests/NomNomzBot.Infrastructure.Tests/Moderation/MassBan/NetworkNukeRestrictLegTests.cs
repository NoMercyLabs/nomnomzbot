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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-MOD-06: the network nuke bans in its origin channel and restricts (Twitch suspicious status RESTRICTED) in
/// every other channel the mass-ban planner includes, which means only channels whose streamer opted in. The
/// reason never travels, and the one-shot revert lifts the restrict as well as the ban.
/// </summary>
public sealed class NetworkNukeRestrictLegTests
{
    private const string Target = "troll-42";

    private static async Task<Result<NetworkNukeBatchDto>> NukeAsync(
        MassBanTestWorld world,
        NetworkNukeService nuke
    )
    {
        Result<NetworkNukeConfirmationDto> confirmation = await nuke.ConfirmAsync(
            world.OwnChannelId,
            MassBanTestWorld.Operator,
            new() { TargetTwitchUserId = Target }
        );
        confirmation.IsSuccess.Should().BeTrue(confirmation.ErrorMessage);
        return await nuke.NukeAsync(
            world.OwnChannelId,
            MassBanTestWorld.Operator,
            new()
            {
                TargetTwitchUserId = Target,
                Reason = "bot raid",
                ConfirmationId = confirmation.Value.ConfirmationId,
            }
        );
    }

    private static MassBanTestWorld WorldWithThreeChannels()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.ServedChannel("o1", "opted_in", accepts: true);
        world.ServedChannel("n1", "never_asked", accepts: false);
        world.UnservedChannel("u1", "unserved");
        world
            .Moderation.UnbanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        world
            .Moderation.RemoveSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(2),
                        call.ArgAt<string>(1),
                        "mod",
                        DateTimeOffset.UnixEpoch,
                        "NO_TREATMENT",
                        []
                    )
                )
            );
        return world;
    }

    [Fact]
    public async Task A_nuke_restricts_only_in_the_opted_in_channel_and_bans_only_in_the_origin()
    {
        MassBanTestWorld world = WorldWithThreeChannels();

        Result<NetworkNukeBatchDto> result = await NukeAsync(world, world.Nuke());

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ChannelCount.Should().Be(2, "the origin ban plus the one opted-in restrict");
        result.Value.Status.Should().Be("active");
        await world
            .Moderation.Received(1)
            .BanUserAsync(world.OwnChannelId, Target, "bot raid", Arg.Any<CancellationToken>());
        await world
            .Moderation.Received(1)
            .AddSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                "o1",
                Target,
                "RESTRICTED",
                Arg.Any<CancellationToken>()
            );
        foreach (string notOptedIn in new[] { "n1", "u1", "own1" })
            await world
                .Moderation.DidNotReceive()
                .AddSuspiciousStatusAsOperatorAsync(
                    Arg.Any<Guid>(),
                    notOptedIn,
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                );
        await world
            .Moderation.DidNotReceive()
            .BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );

        List<RecordEntity> legs = await world
            .Db.Records.IgnoreQueryFilters()
            .Where(r => r.RecordType == "moderation_action")
            .ToListAsync();
        legs.Should().HaveCount(2);
        RecordEntity restrictLeg = legs.Single(r => r.Data.Contains("\"restrict\""));
        restrictLeg.Data.Should().Contain("o1");
        restrictLeg.Data.Should().NotContain("bot raid", "the reason never leaves the origin");
    }

    [Fact]
    public async Task Revert_lifts_the_restrict_in_the_opted_in_channel_and_unbans_the_origin()
    {
        MassBanTestWorld world = WorldWithThreeChannels();
        NetworkNukeService nuke = world.Nuke();
        Result<NetworkNukeBatchDto> nuked = await NukeAsync(world, nuke);

        Result<NetworkNukeBatchDto> reverted = await nuke.RevertAsync(
            MassBanTestWorld.Operator,
            nuked.Value.Id
        );

        reverted.IsSuccess.Should().BeTrue(reverted.ErrorMessage);
        reverted.Value.Status.Should().Be("reverted");
        await world
            .Moderation.Received(1)
            .RemoveSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                "o1",
                Target,
                Arg.Any<CancellationToken>()
            );
        await world
            .Moderation.Received(1)
            .UnbanUserAsync(world.OwnChannelId, Target, Arg.Any<CancellationToken>());
        await world
            .Moderation.DidNotReceive()
            .UnbanUserAsync(
                Arg.Is<Guid>(id => id != world.OwnChannelId),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }
}
