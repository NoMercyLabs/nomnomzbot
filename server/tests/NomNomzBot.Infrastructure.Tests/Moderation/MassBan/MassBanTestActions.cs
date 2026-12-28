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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>What the moderator of a <see cref="MassBanTestWorld"/> does there, through the real services.</summary>
internal static class MassBanTestActions
{
    public const string ListReason = "storm";
    public const string NukeReason = "bot raid";

    /// <summary>Asks for a list of these accounts and lets the worker finish it.</summary>
    public static async Task RunListAsync(this MassBanTestWorld world, params string[] accounts)
    {
        await world
            .Consent()
            .RequestAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                [.. accounts.Select(account => new MassBanTarget(account, ListReason))],
                new MassBanScope([], [])
            );
        for (int pass = 0; pass < 2; pass++)
            await world.Executor().RunAsync(maxBans: 50);
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>Confirms and runs a network nuke from the moderator's own channel.</summary>
    public static async Task<Result<NetworkNukeBatchDto>> RunNukeAsync(
        this MassBanTestWorld world,
        NetworkNukeService nuke,
        string account
    )
    {
        Result<NetworkNukeConfirmationDto> confirmation = await nuke.ConfirmAsync(
            world.OwnChannelId,
            MassBanTestWorld.Operator,
            new() { TargetTwitchUserId = account }
        );
        confirmation.IsSuccess.Should().BeTrue(confirmation.ErrorMessage);
        Result<NetworkNukeBatchDto> nuked = await nuke.NukeAsync(
            world.OwnChannelId,
            MassBanTestWorld.Operator,
            new()
            {
                TargetTwitchUserId = account,
                Reason = NukeReason,
                ConfirmationId = confirmation.Value.ConfirmationId,
            }
        );
        nuked.IsSuccess.Should().BeTrue(nuked.ErrorMessage);

        // The app's save interceptor stamps this moment; the test store has none.
        NetworkNukeBatch batch = await world.Db.NetworkNukeBatches.SingleAsync(row =>
            row.Id == nuked.Value.Id
        );
        batch.CreatedAt = world.Clock.GetUtcNow().UtcDateTime;
        await world.Db.SaveChangesAsync();
        return nuked;
    }

    public static LowTrustStatusService Flags(this MassBanTestWorld world) =>
        new(world.Db, new RecordingEventBus(), world.Clock);

    /// <summary>Asserts how often Twitch was asked to restrict this account in this channel.</summary>
    public static Task RestrictCallsAsync(
        this MassBanTestWorld world,
        string channelTwitchId,
        string account,
        int times
    ) =>
        world
            .Moderation.Received(times)
            .AddSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                channelTwitchId,
                account,
                "RESTRICTED",
                Arg.Any<CancellationToken>()
            );
}
