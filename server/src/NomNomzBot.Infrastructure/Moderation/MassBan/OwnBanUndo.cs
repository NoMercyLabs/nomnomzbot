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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Undoes a ban the bot placed by itself. An account that a mass ban or network nuke still bans stays banned, and
/// one that such a request restricts is restricted before the unban. An unban by hand does not come here.
/// </summary>
public sealed class OwnBanUndo(IApplicationDbContext db, StandingRestriction standing)
{
    /// <summary>The word of the action log for an undo that left the account banned.</summary>
    private const string KeptAction = "ban_kept";

    /// <summary>
    /// Returns the <see cref="MassBanHolders"/> that keeps the account banned, or null when the account was
    /// unbanned. The caller saves its own record of the undo, and the hand-over with it.
    /// </summary>
    internal async Task<Result<string?>> UndoAsync(
        OwnBan ban,
        Func<Task<Result>> unban,
        CancellationToken ct
    )
    {
        string? channelTwitchId = await FindTwitchChannelAsync(ban, ct);
        if (!string.IsNullOrEmpty(channelTwitchId))
        {
            // No list or nuke has the empty id, so none is left out.
            PlacedHold hold = new(
                Guid.Empty,
                channelTwitchId,
                MassBanAction.Ban,
                ban.UserId,
                ban.PlacedAt
            );
            string? holder = await MassBanHandOver.KeepBanAsync(db, hold, ct);
            if (holder is not null)
                return Result.Success<string?>(holder);

            Result restricted = await standing.PlaceAsync(hold, ct);
            if (restricted.IsFailure)
                return restricted.WithValue<string?>(null);
        }

        Result unbanned = await unban();
        return unbanned.WithValue<string?>(null);
    }

    /// <summary>Writes in the action log that the undo left the account banned, and saves.</summary>
    internal async Task<Result> RecordKeptAsync(
        OwnBan ban,
        string holder,
        Guid moderatorId,
        CancellationToken ct
    ) =>
        await ModerationActionRecord.WriteAsync(
            db,
            ban.ChannelId,
            KeptAction,
            ban.Platform,
            ban.UserId,
            $"The bot took its own ban back, but the account stays banned: a {MassBanHolders.NameOf(holder)} still holds it.",
            durationSeconds: null,
            moderatorId.ToString(),
            ct
        );

    // Lists and nukes are Twitch only: the same number on another platform is somebody else.
    private async Task<string?> FindTwitchChannelAsync(OwnBan ban, CancellationToken ct)
    {
        if (ban.Platform != AuthEnums.Platform.Twitch)
            return null;
        return await db
            .Channels.IgnoreQueryFilters()
            .Where(channel =>
                channel.Id == ban.ChannelId && channel.Provider == AuthEnums.Platform.Twitch
            )
            .Select(channel => channel.TwitchChannelId)
            .FirstOrDefaultAsync(ct);
    }
}

/// <summary>A ban the bot placed by itself in one channel, and when.</summary>
internal sealed record OwnBan(Guid ChannelId, string Platform, string UserId, DateTime PlacedAt)
{
    public static OwnBan Of(SpamDetection detection) =>
        new(
            detection.BroadcasterId,
            detection.Provider,
            detection.SubjectPlatformUserId,
            detection.DetectedAt
        );
}

/// <summary>What can keep an account banned after the bot took its own ban back.</summary>
internal static class MassBanHolders
{
    public const string List = "mass_ban";
    public const string Nuke = "network_nuke";

    /// <summary>The name a person reads.</summary>
    public static string NameOf(string holder) => holder == Nuke ? "network nuke" : "mass ban";
}
