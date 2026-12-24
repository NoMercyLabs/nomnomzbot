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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Alerts.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Alerts.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Alerts.Services;

/// <summary>
/// The one alert queue across every platform connection (widgets-overlays.md §1.2). Every enqueue writes the row
/// FIRST — before anything asks whether an overlay is even attached — so a supporter event still produces a
/// queued, dispatchable alert with zero widgets manually installed (the alert system surface is auto-provisioned
/// per channel by <c>SystemWidgetSeedOnOnboardingHandler</c>/<see cref="IWidgetService.EnsureSystemWidgetAsync"/>,
/// never something a streamer clicks "install" on) and zero overlays connected.
/// <para>
/// Delivery is then attempted opportunistically against the SAME <c>IOverlayPresenceRegistry</c> presence check
/// that closed the identical TTS gap: only a live overlay connection moves the row to
/// <see cref="AlertQueueStatus.Delivered"/>; a push into an empty group never does.
/// </para>
/// </summary>
public sealed class AlertQueueService : IAlertQueueService
{
    // Not a gallery item any more (widgets-overlays.md §1.2 header) — the alert surface's stable natural
    // key in the (trimmed) first-party catalogue, matching FirstPartyWidgetCatalogue's "alerts" entry.
    private const string AlertsSurfaceNaturalKey = "alerts";

    // Bounded like RenderedAlertCapture (widget-quality-audit precedent): a per-broadcaster queue this small
    // is pruned on write rather than by a background job.
    private const int MaxEntriesPerBroadcaster = 100;

    private readonly IApplicationDbContext _db;
    private readonly IWidgetService _widgets;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly IWidgetEventNotifier _notifier;
    private readonly TimeProvider _clock;
    private readonly ILockdownService _lockdown;

    public AlertQueueService(
        IApplicationDbContext db,
        IWidgetService widgets,
        IOverlayPresenceRegistry presence,
        IWidgetEventNotifier notifier,
        TimeProvider clock,
        ILockdownService lockdown
    )
    {
        _lockdown = lockdown;
        _db = db;
        _widgets = widgets;
        _presence = presence;
        _notifier = notifier;
        _clock = clock;
    }

    public async Task<Result<AlertQueueEntryDto>> EnqueueAsync(
        Guid broadcasterId,
        string provider,
        string kind,
        object payload,
        CancellationToken cancellationToken = default
    )
    {
        if (broadcasterId == Guid.Empty)
            return Errors.ChannelNotFound<AlertQueueEntryDto>(broadcasterId.ToString());

        // The streamer has one set of overlays, on the config owner (D1): a linked chat's alert queues there.
        Guid overlayChannelId = await ConfigOwner.ResolveAsync(
            _db,
            broadcasterId,
            cancellationToken
        );
        AlertQueueEntry entry = new()
        {
            BroadcasterId = overlayChannelId,
            Provider = provider,
            Kind = kind,
            PayloadJson = JsonSerializer.Serialize(payload),
            Status = AlertQueueStatus.Queued,
        };
        _db.AlertQueueEntries.Add(entry);
        await _db.SaveChangesAsync(cancellationToken);

        // Get-or-create the auto-provisioned alert system surface (idempotent — the common case is the
        // onboarding seeder already created it) purely to resolve the widget id the presence registry keys
        // its attachment map by. This never surfaces as a gallery "install" to the streamer.
        Result<WidgetDetail> surface = await _widgets.EnsureSystemWidgetAsync(
            overlayChannelId.ToString(),
            AlertsSurfaceNaturalKey,
            cancellationToken
        );

        // Same gate as WidgetAlertRouting.Subscribers: a turned-off widget, or one not listening for this
        // event, gets nothing. The entry then stays Queued, exactly like "no page attached".
        if (
            surface is { IsSuccess: true, Value.IsEnabled: true }
            && Widget.Wants(surface.Value.EventSubscriptions, kind)
            && _presence.IsWidgetAttached(overlayChannelId, surface.Value.Id)
            // The send would be dropped during a lockdown; the entry must not claim it was delivered.
            && !await AlertsSilencedAsync(overlayChannelId, broadcasterId, cancellationToken)
        )
        {
            await _notifier.SendWidgetEventAsync(
                overlayChannelId,
                surface.Value.Id,
                kind,
                payload,
                cancellationToken
            );
            entry.Status = AlertQueueStatus.Delivered;
            entry.DeliveredAt = _clock.GetUtcNow().UtcDateTime;
            await _db.SaveChangesAsync(cancellationToken);
        }

        await PruneAsync(overlayChannelId, cancellationToken);

        return Result.Success(ToDto(entry));
    }

    /// <summary>A lockdown of the chat the alert came from counts, and so does one of the overlays' own channel.</summary>
    private async Task<bool> AlertsSilencedAsync(
        Guid overlayChannelId,
        Guid eventChannelId,
        CancellationToken cancellationToken
    ) =>
        await IsSilencedAsync(overlayChannelId, cancellationToken)
        || (
            eventChannelId != overlayChannelId
            && await IsSilencedAsync(eventChannelId, cancellationToken)
        );

    public Task<bool> IsSilencedAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) => _lockdown.IsOutputSilencedAsync(broadcasterId, LockdownOutput.Alerts, cancellationToken);

    public async Task<Result<AlertQueueDto>> GetQueueAsync(
        Guid broadcasterId,
        int limit = 50,
        CancellationToken cancellationToken = default
    )
    {
        if (broadcasterId == Guid.Empty)
            return Errors.ChannelNotFound<AlertQueueDto>(broadcasterId.ToString());

        // A linked channel's alerts wait in the config owner's queue (D1), which its own tenant filter hides.
        Guid overlayChannelId = await ConfigOwner.ResolveAsync(
            _db,
            broadcasterId,
            cancellationToken
        );
        List<AlertQueueEntry> entries = await _db
            .AlertQueueEntries.IgnoreQueryFilters()
            .Where(entry => entry.BroadcasterId == overlayChannelId)
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        Result<WidgetDetail> surface = await FindSurfaceAsync(
            broadcasterId,
            overlayChannelId,
            cancellationToken
        );
        bool connected =
            surface.IsSuccess && _presence.IsWidgetAttached(overlayChannelId, surface.Value.Id);

        return Result.Success(new AlertQueueDto(connected, [.. entries.Select(ToDto)]));
    }

    // Only the owner's own request may install the surface: an install under another tenant would duplicate it.
    private Task<Result<WidgetDetail>> FindSurfaceAsync(
        Guid broadcasterId,
        Guid overlayChannelId,
        CancellationToken cancellationToken
    )
    {
        if (overlayChannelId == broadcasterId)
            return _widgets.EnsureSystemWidgetAsync(
                broadcasterId.ToString(),
                AlertsSurfaceNaturalKey,
                cancellationToken
            );

        return _widgets.FindInstalledAsync(
            overlayChannelId.ToString(),
            AlertsSurfaceNaturalKey,
            cancellationToken
        );
    }

    private async Task PruneAsync(Guid broadcasterId, CancellationToken cancellationToken)
    {
        List<Guid> staleIds = await _db
            .AlertQueueEntries.Where(e => e.BroadcasterId == broadcasterId)
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Skip(MaxEntriesPerBroadcaster)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        if (staleIds.Count == 0)
            return;

        await _db
            .AlertQueueEntries.Where(e => staleIds.Contains(e.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static AlertQueueEntryDto ToDto(AlertQueueEntry entry) =>
        new(
            entry.Id,
            entry.Provider,
            entry.Kind,
            entry.PayloadJson,
            entry.Status,
            entry.CreatedAt,
            entry.DeliveredAt
        );
}
