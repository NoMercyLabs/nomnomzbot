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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>Marks a person as banned when the platform tells it, also when the ban was made outside the bot.</summary>
public sealed class UserBannedRecordHandler(IApplicationDbContext db)
    : IEventHandler<UserBannedEvent>
{
    public Task HandleAsync(UserBannedEvent @event, CancellationToken ct = default) =>
        BanRecords.MarkAsync(
            db,
            @event.BroadcasterId,
            @event.Provider,
            new(
                @event.TargetUserId,
                @event.TargetLogin ?? "",
                @event.TargetDisplayName,
                ProfileImageUrl: null,
                @event.Reason ?? "",
                @event.ModeratorDisplayName ?? "",
                @event.OccurredAt.UtcDateTime
            ),
            ct
        );
}

/// <summary>Removes the mark when the ban is lifted. Only Twitch sends this event.</summary>
public sealed class UserUnbannedRecordHandler(IApplicationDbContext db)
    : IEventHandler<UserUnbannedEvent>
{
    public Task HandleAsync(UserUnbannedEvent @event, CancellationToken ct = default) =>
        BanRecords.ClearAsync(
            db,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.TargetUserId,
            @event.OccurredAt.UtcDateTime,
            ct
        );
}
