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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Enums;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The unified moderation review queue (moderation.md J.1). This slice covers the AutoMod held-message path:
/// <c>automod.message.hold</c> enqueues a pending row (via <see cref="EnqueueHeldMessageAsync"/>, called by the
/// AutoMod event handler, not the dashboard); a moderator lists the pending queue and resolves each item, which
/// relays through Helix to release/drop the held Twitch message.
/// </summary>
public interface IModerationQueueService
{
    /// <summary>
    /// Enqueue a held message (status=pending). Called by the AutoMod event handler (the default source) and by
    /// the chat-filter handler (<see cref="ModerationQueueSource.ChatFilter"/>, where <paramref name="autoModMessageId"/>
    /// is the chat message id and <paramref name="category"/> is the filter name). <paramref name="provider"/> is the
    /// platform the sender's id belongs to. <paramref name="removedFromChat"/> tells whether a chat-filter line was
    /// really deleted; null when the source does not know.
    /// </summary>
    Task<Result<Guid>> EnqueueHeldMessageAsync(
        Guid broadcasterId,
        string autoModMessageId,
        string twitchUserId,
        string username,
        string messageContent,
        string category,
        CancellationToken cancellationToken = default,
        ModerationQueueSource source = ModerationQueueSource.AutoMod,
        string provider = AuthEnums.Platform.Twitch,
        bool? removedFromChat = null
    );

    /// <summary>
    /// Flag a viewer for a human (source=<paramref name="source"/>, status=pending) when the bot noticed a problem
    /// it did not act on by itself — no chat message is held. Returns the existing pending row's id instead of
    /// adding a second one while the same viewer already has a pending flag from the same source.
    /// </summary>
    Task<Result<Guid>> EnqueueFlagAsync(
        Guid broadcasterId,
        ModerationQueueSource source,
        Guid targetUserId,
        string twitchUserId,
        string? username,
        string reason,
        CancellationToken cancellationToken = default,
        string provider = AuthEnums.Platform.Twitch
    );

    /// <summary>
    /// Mark a held-message row resolved from a Twitch-reported update (another moderator, or Twitch auto-expiry) —
    /// found by its AutoMod message id. A no-op (not a failure) when no matching pending row exists — the update
    /// may race the enqueue, or arrive for a message this instance never held. <c>ResolvedByUserId</c> stays
    /// null: the resolution happened outside this dashboard; <paramref name="resolvedByName"/> is the Twitch
    /// moderator's display name, shown live in the chat feed only.
    /// </summary>
    Task ApplyExternalResolutionAsync(
        Guid broadcasterId,
        string autoModMessageId,
        string twitchStatus,
        CancellationToken cancellationToken = default,
        string? resolvedByName = null
    );

    /// <summary>List the channel's queue items filtered by <paramref name="status"/> (pending / approved / denied / expired), newest first.</summary>
    Task<Result<List<ModerationQueueItemDto>>> ListAsync(
        string broadcasterId,
        string status,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Resolve a pending item — <c>approve</c> releases the held message to chat, <c>deny</c> drops it. Relays
    /// through Helix <c>POST /moderation/automod/message</c> before recording the local resolution; a Helix
    /// failure leaves the row pending so the moderator can retry. A deny may carry a follow-up timeout/ban
    /// against the sender, executed as the acting operator and recorded like any other mod action. A follow-up
    /// failure never undoes the deny — the row stays <c>denied</c> and the failure is reported via
    /// <see cref="ResolveModerationQueueItemResultDto.FollowUpError"/>.
    /// </summary>
    Task<Result<ResolveModerationQueueItemResultDto>> ResolveAsync(
        string broadcasterId,
        Guid queueItemId,
        ResolveModerationQueueItemRequest request,
        string? resolverUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Close every pending AutoMod row older than <paramref name="olderThan"/> as <c>expired</c> (a backstop for a
    /// missed <c>automod.message.update</c>) and tell the dashboard. Returns how many rows it closed.
    /// </summary>
    Task<int> ExpireStaleAutoModAsync(
        TimeSpan olderThan,
        CancellationToken cancellationToken = default
    );
}
