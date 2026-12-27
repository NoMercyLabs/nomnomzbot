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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The outgoing raid as the dashboard sees it: a push that says it changed, and the read that gives it. A
/// dashboard that opens in the middle of a raid only does the read.
/// </summary>
public sealed class OutgoingRaidFeed(
    IOutgoingRaidStreamGate raids,
    IDashboardNotifier notifier,
    IHubUserEnricher viewers,
    ITwitchUsersApi users
)
{
    public const string Method = "outgoing_raid";

    public Task PushAsync(Guid broadcasterId, CancellationToken ct = default) =>
        raids.Current(broadcasterId) switch
        {
            null => Task.CompletedTask,
            OutgoingRaidState raid => notifier.NotifyChannelAsync(
                broadcasterId.ToString(),
                Method,
                new OutgoingRaidChangedDto(StatusName(raid.Status)),
                ct
            ),
        };

    /// <summary>Null when no raid goes out and none just ended.</summary>
    public async Task<OutgoingRaidDto?> ReadAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        OutgoingRaidState? raid = raids.Current(broadcasterId);
        if (raid is null)
            return null;

        return new(
            StatusName(raid.Status),
            raid.Target.UserId,
            raid.Target.DisplayName,
            await AvatarUrlAsync(broadcasterId, raid.Target.UserId, ct),
            raid.Target.Viewers,
            raid.StartedAt,
            raid.LeavesAt,
            raid.ShowUntil
        );
    }

    // The raided channel often never chatted here, so Twitch is asked when the bot has no picture on file.
    private async Task<string?> AvatarUrlAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        HubUserEnrichment? known = await viewers.EnrichAsync(
            broadcasterId,
            AuthEnums.Platform.Twitch,
            twitchUserId,
            ct
        );
        if (!string.IsNullOrEmpty(known?.AvatarUrl))
            return known.AvatarUrl;

        Result<IReadOnlyList<TwitchUser>> found = await users.GetUsersByIdsAsync(
            [twitchUserId],
            ct
        );
        return found.IsSuccess switch
        {
            true => found.Value.FirstOrDefault()?.ProfileImageUrl,
            false => null,
        };
    }

    private static string StatusName(OutgoingRaidStatus status) =>
        status switch
        {
            OutgoingRaidStatus.Started => "started",
            OutgoingRaidStatus.Cancelled => "cancelled",
            OutgoingRaidStatus.Gone => "gone",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}
