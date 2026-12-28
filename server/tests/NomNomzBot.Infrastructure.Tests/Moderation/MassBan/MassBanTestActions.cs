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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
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

    /// <summary>Lets the days pass and deletes the lists and nukes that ended 90 days before.</summary>
    public static async Task TrimAfterAsync(this MassBanTestWorld world, int days)
    {
        world.Clock.Advance(TimeSpan.FromDays(days));
        await SharedBanListRetention.TrimAsync(
            world.Db,
            world.Clock.GetUtcNow().UtcDateTime.AddDays(-90),
            CancellationToken.None
        );
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>Takes a list back and lets the worker finish it.</summary>
    public static async Task TakeListBackAsync(this MassBanTestWorld world, Guid batchId)
    {
        Result<MassBanTakeBackDto> pressed = await world
            .TakeBack()
            .RequestAsync(MassBanTestWorld.Operator, batchId);
        pressed.IsSuccess.Should().BeTrue(pressed.ErrorMessage);
        await world.TakeBack().RunAsync(maxAccounts: 50);
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Lets Twitch remember its bans: a second ban of an account is refused and an unban frees it. Returns the
    /// accounts that are banned now.
    /// </summary>
    public static HashSet<string> RememberBans(this MassBanTestWorld world)
    {
        HashSet<string> banned = [];
        world
            .Moderation.BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                banned.Add(call.ArgAt<string>(2)) switch
                {
                    true => Result.Success(
                        new TwitchBanResult(
                            call.ArgAt<string>(1),
                            "mod",
                            call.ArgAt<string>(2),
                            world.Clock.GetUtcNow(),
                            null
                        )
                    ),
                    false => Result.Failure<TwitchBanResult>(
                        "Twitch request failed (400).",
                        TwitchErrorCodes.TwitchError,
                        "The user specified in the user_id field is already banned."
                    ),
                }
            );
        world
            .Moderation.UnbanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                banned.Remove(call.ArgAt<string>(2));
                return Result.Success();
            });
        return banned;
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
