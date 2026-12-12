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

using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// S-MOD-OWNER-WATCH: the owner and co-owners must learn when the moderator list of their channel changes,
/// because a hijacked streamer account or a bad mod starts with a new moderator. Each add or remove writes one
/// durable security notice naming the moderator, which the action-required inbox then shows.
/// </summary>
public sealed class ModeratorRosterNoticeHandler(ISecurityNoticeService notices)
    : IEventHandler<ModeratorAddedEvent>,
        IEventHandler<ModeratorRemovedEvent>
{
    public const string AddedNoticeType = "moderator_added";
    public const string RemovedNoticeType = "moderator_removed";

    public Task HandleAsync(
        ModeratorAddedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        RecordAsync(
            @event.BroadcasterId,
            AddedNoticeType,
            $"{@event.UserDisplayName} became a moderator of the channel.",
            @event.UserDisplayName,
            cancellationToken
        );

    public Task HandleAsync(
        ModeratorRemovedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        RecordAsync(
            @event.BroadcasterId,
            RemovedNoticeType,
            $"{@event.UserDisplayName} is no longer a moderator of the channel.",
            @event.UserDisplayName,
            cancellationToken
        );

    private Task RecordAsync(
        Guid broadcasterId,
        string noticeType,
        string summary,
        string moderatorName,
        CancellationToken cancellationToken
    ) =>
        notices.RecordAsync(
            new RecordSecurityNoticeRequest(
                broadcasterId,
                noticeType,
                summary,
                ActorPrincipalId: null,
                TargetUserId: null,
                AccessGrantId: null,
                Reason: moderatorName,
                Scope: null,
                ExpiresAt: null
            ),
            cancellationToken
        );
}
