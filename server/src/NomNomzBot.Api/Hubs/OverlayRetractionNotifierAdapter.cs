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

using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Adapts the Application-layer <see cref="IOverlayRetractionNotifier"/> abstraction to the
/// <see cref="IWidgetNotifier"/> SignalR hub — bridges the Infrastructure→API dependency boundary so
/// <c>OverlayModerationRetractionHandler</c> never takes a direct reference to the SignalR layer. What a linked
/// Kick or YouTube chat shows or says is on the pages of the main channel, so a removal goes there too.
/// </summary>
internal sealed class OverlayRetractionNotifierAdapter(
    IWidgetNotifier notifier,
    IChannelRegistry channels
) : IOverlayRetractionNotifier
{
    public async Task RetractAsync(
        Guid broadcasterId,
        string? sourceMessageId,
        string? authorPlatform,
        string? authorUserId,
        string reason,
        CancellationToken ct = default
    )
    {
        Guid mainChannelId = channels.Get(broadcasterId)?.ConfigBroadcasterId ?? broadcasterId;
        HashSet<Guid> pageOwners = [broadcasterId, mainChannelId];
        foreach (Guid pageOwner in pageOwners)
            await notifier.RetractAsync(
                pageOwner.ToString(),
                new(pageOwner, sourceMessageId, authorUserId, reason, authorPlatform),
                ct
            );
    }
}
