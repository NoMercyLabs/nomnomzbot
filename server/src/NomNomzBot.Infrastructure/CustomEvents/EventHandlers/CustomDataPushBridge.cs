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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Domain.Webhooks.Events;

namespace NomNomzBot.Infrastructure.CustomEvents.EventHandlers;

public sealed class CustomDataPushBridge
    : IEventHandler<InboundWebhookReceivedEvent>,
        IEventHandler<InboundWebhookRejectedEvent>
{
    private readonly IApplicationDbContext _db;
    private readonly IEventJournal _journal;
    private readonly ICustomDataIngestService _ingest;
    private readonly IEventBus _bus;
    private readonly ILogger<CustomDataPushBridge> _logger;

    public CustomDataPushBridge(
        IApplicationDbContext db,
        IEventJournal journal,
        ICustomDataIngestService ingest,
        IEventBus bus,
        ILogger<CustomDataPushBridge> logger
    )
    {
        _bus = bus;
        _db = db;
        _journal = journal;
        _ingest = ingest;
        _logger = logger;
    }

    public async Task HandleAsync(
        InboundWebhookReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.WasDuplicate || @event.BroadcasterId == Guid.Empty)
            return; // A redelivery the journal already had, or no tenant.

        CustomDataSource? source = await _db.CustomDataSources.FirstOrDefaultAsync(
            s =>
                s.BroadcasterId == @event.BroadcasterId
                && s.InboundWebhookEndpointId == @event.InboundEndpointId,
            cancellationToken
        );
        if (source is null)
            return; // The endpoint belongs to something other than a custom data source.

        Result<EventRecord> record = await _journal.GetByEventIdAsync(
            @event.JournalEventId,
            cancellationToken
        );
        if (record.IsFailure)
        {
            _logger.LogWarning(
                "Custom data push bridge could not load journal payload {EventId} for {Source} on {Channel}.",
                @event.JournalEventId,
                source.Name,
                @event.BroadcasterId
            );
            return;
        }

        Result ingested = await _ingest.IngestAsync(
            source.BroadcasterId,
            source.Id,
            FlatPayloadUnflattener.Unflatten(record.Value.PayloadJson),
            cancellationToken
        );
        if (ingested.IsSuccess)
        {
            await StoreErrorAsync(source, error: null, cancellationToken);
            return;
        }

        _logger.LogWarning(
            "Custom data push ingest failed for {Source} on {Channel}: {Error}",
            source.Name,
            @event.BroadcasterId,
            ingested.ErrorMessage
        );
        if (ingested.ErrorMessage == CustomDataFeedFailure.DataTooLarge)
            await StoreErrorAsync(source, CustomDataFeedFailure.DataTooLarge, cancellationToken);
    }

    /// <summary>The sender got a 413; the streamer reads the same reason on the feed page.</summary>
    public async Task HandleAsync(
        InboundWebhookRejectedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.Reason != WebhookRejectReason.PayloadTooLarge)
            return;

        CustomDataSource? source = await _db.CustomDataSources.FirstOrDefaultAsync(
            candidate =>
                candidate.BroadcasterId == @event.BroadcasterId
                && candidate.InboundWebhookEndpointId == @event.InboundEndpointId,
            cancellationToken
        );
        if (source is not null)
            await StoreErrorAsync(source, CustomDataFeedFailure.DataTooLarge, cancellationToken);
    }

    private async Task StoreErrorAsync(
        CustomDataSource source,
        string? error,
        CancellationToken cancellationToken
    )
    {
        if (source.LastError == error)
            return;

        source.LastError = error;
        await _db.SaveChangesAsync(cancellationToken);
        await _bus.PublishAsync(
            new CustomDataSourceChangedEvent
            {
                BroadcasterId = source.BroadcasterId,
                SourceName = source.Name,
                Change = "updated",
            },
            cancellationToken
        );
    }
}
