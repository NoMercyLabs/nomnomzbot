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
using NomNomzBot.Domain.Moderation.Events;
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
    public static Task RunListAsync(this MassBanTestWorld world, params string[] accounts) =>
        world.RunListAsAsync(MassBanTestWorld.Operator, accounts);

    /// <summary>The same for a list another moderator asks for.</summary>
    public static async Task RunListAsAsync(
        this MassBanTestWorld world,
        Guid moderator,
        params string[] accounts
    )
    {
        await world
            .Consent()
            .RequestAsync(
                moderator,
                "Stoney",
                [.. accounts.Select(account => new MassBanTarget(account, ListReason))],
                new MassBanScope([], [])
            );
        // One pass does one channel of a list.
        int passes = await world.Db.MassBanBatches.CountAsync();
        for (int pass = 0; pass < passes; pass++)
            await world.Executor().RunAsync(maxBans: 50);
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>Confirms and runs a network nuke from the moderator's own channel.</summary>
    public static Task<Result<NetworkNukeBatchDto>> RunNukeAsync(
        this MassBanTestWorld world,
        NetworkNukeService nuke,
        string account
    ) => world.RunNukeAsAsync(MassBanTestWorld.Operator, world.OwnChannelId, nuke, account);

    /// <summary>The same for a nuke another moderator starts in another channel.</summary>
    public static async Task<Result<NetworkNukeBatchDto>> RunNukeAsAsync(
        this MassBanTestWorld world,
        Guid moderator,
        Guid origin,
        NetworkNukeService nuke,
        string account
    )
    {
        Result<NetworkNukeConfirmationDto> confirmation = await nuke.ConfirmAsync(
            origin,
            moderator,
            new() { TargetTwitchUserId = account }
        );
        confirmation.IsSuccess.Should().BeTrue(confirmation.ErrorMessage);
        Result<NetworkNukeBatchDto> nuked = await nuke.NukeAsync(
            origin,
            moderator,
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
    public static async Task TakeListBackAsync(
        this MassBanTestWorld world,
        Guid batchId,
        Guid? moderator = null
    )
    {
        Result<MassBanTakeBackDto> pressed = await world
            .TakeBack()
            .RequestAsync(moderator ?? MassBanTestWorld.Operator, batchId);
        pressed.IsSuccess.Should().BeTrue(pressed.ErrorMessage);
        int passes = await world.Db.MassBanBatches.CountAsync();
        for (int pass = 0; pass < passes; pass++)
            await world.TakeBack().RunAsync(maxAccounts: 50);
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Runs a list or a nuke of this moderator, which bans in their own channel and restricts elsewhere. Returns
    /// what to take back.
    /// </summary>
    public static async Task<Guid> PlaceRequestAsync(
        this MassBanTestWorld world,
        Guid moderator,
        Guid ownChannelId,
        bool isNuke,
        string account,
        params string[] alsoOnTheList
    )
    {
        if (isNuke)
        {
            Result<NetworkNukeBatchDto> nuked = await world.RunNukeAsAsync(
                moderator,
                ownChannelId,
                world.Nuke(),
                account
            );
            world.Db.ChangeTracker.Clear();
            return nuked.Value.Id;
        }
        await world.RunListAsAsync(moderator, [account, .. alsoOnTheList]);
        return await world
            .Db.MassBanBatches.Where(batch =>
                batch.OperatorUserId == moderator && batch.ChannelId == ownChannelId
            )
            .OrderByDescending(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .FirstAsync();
    }

    /// <summary>Takes back what <see cref="PlaceRequestAsync"/> placed.</summary>
    public static async Task TakeRequestBackAsync(
        this MassBanTestWorld world,
        Guid moderator,
        Guid requestId,
        bool isNuke
    )
    {
        if (!isNuke)
        {
            await world.TakeListBackAsync(requestId, moderator);
            return;
        }
        Result<NetworkNukeBatchDto> reverted = await world.Nuke().RevertAsync(moderator, requestId);
        reverted.IsSuccess.Should().BeTrue(reverted.ErrorMessage);
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Lets Twitch remember the bans in the moderator's own channel: a second ban of an account is refused and an
    /// unban frees it. Returns the accounts that are banned now.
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
            .Returns(call => BanAnswer(banned, call.ArgAt<string>(2), world.Clock.GetUtcNow()));
        world
            .Moderation.BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => BanAnswer(banned, call.ArgAt<string>(1), world.Clock.GetUtcNow()));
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
        world
            .Moderation.UnbanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                banned.Remove(call.ArgAt<string>(1));
                return Result.Success();
            });
        return banned;
    }

    private static Result<TwitchBanResult> BanAnswer(
        HashSet<string> banned,
        string account,
        DateTimeOffset at
    ) =>
        banned.Add(account) switch
        {
            true => Result.Success(new TwitchBanResult("9001", "mod", account, at, null)),
            false => Result.Failure<TwitchBanResult>(
                "Twitch request failed (400).",
                TwitchErrorCodes.TwitchError,
                "The user specified in the user_id field is already banned."
            ),
        };

    /// <summary>
    /// Lets Twitch remember its restrictions, which it accepts twice. Returns the accounts that are restricted now,
    /// each with its channel.
    /// </summary>
    public static HashSet<(string ChannelTwitchId, string Account)> RememberRestrictions(
        this MassBanTestWorld world
    )
    {
        HashSet<(string ChannelTwitchId, string Account)> restricted = [];
        world
            .Moderation.When(twitch =>
                twitch.AddSuspiciousStatusAsOperatorAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(call => restricted.Add((call.ArgAt<string>(1), call.ArgAt<string>(2))));
        world
            .Moderation.When(twitch =>
                twitch.RemoveSuspiciousStatusAsOperatorAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(call => restricted.Remove((call.ArgAt<string>(1), call.ArgAt<string>(2))));
        return restricted;
    }

    public static LowTrustStatusService Flags(this MassBanTestWorld world) =>
        new(world.Db, new RecordingEventBus(), world.Clock);

    /// <summary>Twitch reports every restriction with an event; this is what the bot keeps of it.</summary>
    public static async Task ReportRestrictionAsync(
        this MassBanTestWorld world,
        Guid channelId,
        string account
    )
    {
        await world
            .Flags()
            .ApplyAsync(
                channelId,
                account,
                LowTrustStatuses.Restricted,
                banEvasionEvaluation: null
            );
        world.Db.ChangeTracker.Clear();
    }

    /// <summary>Twitch reports that a restriction ended, whoever ended it.</summary>
    public static async Task ReportLiftAsync(
        this MassBanTestWorld world,
        Guid channelId,
        string account
    )
    {
        await new MassBanRestrictionLiftedHandler(world.Db).HandleAsync(
            new SuspiciousUserUpdatedEvent
            {
                BroadcasterId = channelId,
                UserId = account,
                UserDisplayName = "Lifted",
                UserLogin = "lifted",
                ModeratorId = "8001",
                ModeratorDisplayName = "Mod",
                LowTrustStatus = "none",
            }
        );
        await world
            .Flags()
            .ApplyAsync(channelId, account, LowTrustStatuses.None, banEvasionEvaluation: null);
    }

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
