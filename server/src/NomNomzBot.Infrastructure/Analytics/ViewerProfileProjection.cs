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
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Analytics;

/// <summary>
/// Folds the journal into the per-viewer-per-channel profile (analytics.md §3.1, schema M.1 — the anonymization
/// anchor). Resolves the viewer-as-User + the profile anchor via the shared <see cref="ViewerResolver"/>
/// ([[viewer-identity-is-user]]), then folds the aggregates it owns. PII snapshots come from the journal payload,
/// so a GDPR-scrubbed payload re-projects anonymized. Folds chat today; extends to the other activity events next.
/// </summary>
public sealed class ViewerProfileProjection(IApplicationDbContext db, ViewerResolver resolver)
    : IProjection
{
    // "FollowEvent" is the live EventSub translation; "NewFollowerEvent" only exists in journals written by
    // legacy imports before the follow event was canonicalized — both must fold or a rebuild undercounts.
    private static readonly HashSet<string> Subscribed = new(StringComparer.Ordinal)
    {
        "ChatMessageReceivedEvent",
        "FollowEvent",
        "NewFollowerEvent",
        "RewardRedeemedEvent",
        "NewSubscriptionEvent",
        "ResubscriptionEvent",
        "SongRequestedEvent",
        "CommandExecutedEvent",
    };

    public string Name => "viewer-profile";
    public bool IsGlobal => false;
    public IReadOnlySet<string> SubscribedEventTypes => Subscribed;

    public async Task<Result> ApplyAsync(
        EventRecord @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId is not { } broadcasterId)
            return Result.Success();

        JObject? payload = ViewerResolver.TryParse(@event.PayloadJson);
        if (payload is null)
            return Result.Success();
        // A command run that did not do its work is not "used" (the same rule as ViewerEngagementDaily).
        if (
            @event.EventType == "CommandExecutedEvent"
            && payload["Succeeded"]?.Value<bool?>() != true
        )
            return Result.Success();

        (string Provider, string ExternalUserId, string Login, string Display)? identity = (
            @event.EventType == "SongRequestedEvent"
        ) switch
        {
            true => SongRequesterIdentity(payload),
            false => ViewerResolver.ParseIdentity(payload),
        };
        if (identity is null)
            return Result.Success();

        ViewerProfile? profile = await resolver.ResolveAsync(
            broadcasterId,
            identity.Value.Provider,
            identity.Value.ExternalUserId,
            identity.Value.Login,
            identity.Value.Display,
            cancellationToken
        );
        if (profile is null)
            return Result.Success();

        profile.UsernameSnapshot = identity.Value.Login;
        profile.DisplayNameSnapshot = identity.Value.Display;
        profile.FirstSeenAt ??= @event.OccurredAt;
        profile.LastSeenAt = @event.OccurredAt;

        // Fold the aggregate this event type contributes to the per-viewer profile.
        switch (@event.EventType)
        {
            case "ChatMessageReceivedEvent":
                profile.TotalMessages++;
                profile.IsSubscriber = payload["IsSubscriber"]?.Value<bool?>() ?? false;
                break;
            case "FollowEvent":
            case "NewFollowerEvent":
                profile.IsFollower = true;
                break;
            case "RewardRedeemedEvent":
                profile.TotalRedemptions++;
                break;
            case "SongRequestedEvent":
                profile.TotalSongRequests++;
                break;
            case "CommandExecutedEvent":
                profile.TotalCommandsUsed++;
                break;
            case "NewSubscriptionEvent":
            case "ResubscriptionEvent":
                profile.IsSubscriber = true;
                profile.SubTier = payload["Tier"]?.Value<string>() ?? profile.SubTier;
                break;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// The requester of an accepted song request. The event's UserId holds a display name (journal rows written
    /// before RequesterUserId existed, dashboard and script requests), never a platform id, so only the
    /// RequesterUserId counts: a row without one names no viewer and a replay must not invent one.
    /// </summary>
    private static (
        string Provider,
        string ExternalUserId,
        string Login,
        string Display
    )? SongRequesterIdentity(JObject payload)
    {
        string? requesterUserId = payload["RequesterUserId"]?.Value<string>();
        if (string.IsNullOrEmpty(requesterUserId))
            return null;

        string display = payload["UserDisplayName"]?.Value<string>() ?? requesterUserId;
        return (AuthEnums.Platform.Twitch, requesterUserId, display.ToLowerInvariant(), display);
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<ViewerProfile> rows = await (
            broadcasterId switch
            {
                { } id => db.ViewerProfiles.Where(p => p.BroadcasterId == id),
                _ => db.ViewerProfiles,
            }
        ).ToListAsync(cancellationToken);

        // Zero the folded aggregates in place (the row is the soft-delete anchor — never hard-removed on rebuild).
        // TotalWatchSeconds is deliberately NOT reset here: it is owned end to end by WatchSessionProjection (folded
        // there, zeroed by its ResetAsync), so a rebuild of either projection stays consistent.
        foreach (ViewerProfile profile in rows)
        {
            profile.TotalMessages = 0;
            profile.TotalCommandsUsed = 0;
            profile.TotalRedemptions = 0;
            profile.TotalSongRequests = 0;
            profile.FirstSeenAt = null;
            profile.LastSeenAt = null;
            profile.IsFollower = false;
            profile.IsSubscriber = false;
            profile.SubTier = null;
        }
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
