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
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.MediaShare.Playback;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Sends through the ungated notifier: the gated one asks the lockdown service, which calls this class.
/// </summary>
internal sealed class LockdownStreamNotifier(
    WidgetNotifier notifier,
    IOverlayAudioLane lane,
    IServiceScopeFactory scopes
) : ILockdownStreamNotifier
{
    /// <summary>A retraction with this reason and no ids means: drop everything (overlay SDK, alerts).</summary>
    public const string ClearReason = "lockdown";

    // A reload would start the shared clip again, and the chat box would show its old lines again.
    private static readonly HashSet<string> NotReloaded = ["media_share", "chat_box"];

    public async Task ClearAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        Guid overlayChannelId = await OverlayChannelAsync(scope, broadcasterId, ct);

        lane.Clear(broadcasterId);
        lane.Clear(overlayChannelId);
        await notifier.RetractAsync(
            overlayChannelId.ToString(),
            new(overlayChannelId, SourceMessageId: null, AuthorUserId: null, ClearReason),
            ct
        );
        await scope
            .ServiceProvider.GetRequiredService<IMediaSharePlaybackService>()
            .HoldForLockdownAsync(overlayChannelId, ct);
    }

    public async Task RefreshAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Guid overlayChannelId = await OverlayChannelAsync(scope, broadcasterId, ct);
        List<string> standing =
        [
            .. scope
                .ServiceProvider.GetServices<IWidgetSeedProvider>()
                .Select(provider => provider.NaturalKey)
                .Where(key => !NotReloaded.Contains(key)),
        ];

        List<Guid> widgetIds = await db
            .Widgets.IgnoreQueryFilters()
            .Where(w =>
                w.BroadcasterId == overlayChannelId
                && w.IsEnabled
                && w.DeletedAt == null
                && db.WidgetGalleryItems.Any(i =>
                    i.Id == w.GalleryItemId
                    && i.NaturalKey != null
                    && standing.Contains(i.NaturalKey)
                )
            )
            .Select(w => w.Id)
            .ToListAsync(ct);
        foreach (Guid widgetId in widgetIds)
            await notifier.ReloadWidgetAsync(overlayChannelId.ToString(), widgetId.ToString(), ct);

        await scope
            .ServiceProvider.GetRequiredService<IMediaSharePlaybackService>()
            .ResumeAfterLockdownAsync(overlayChannelId, ct);
        await scope
            .ServiceProvider.GetRequiredService<MediaShareAutoStartHandler>()
            .StartNextAsync(overlayChannelId, ct);
    }

    // A linked chat has no overlays of its own: they are on the config owner's channel (D1).
    private static Task<Guid> OverlayChannelAsync(
        AsyncServiceScope scope,
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        ConfigOwner.ResolveAsync(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            broadcasterId,
            ct
        );
}
