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
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;

namespace NomNomzBot.Application.Contracts.Webhooks;

/// <summary>
/// Outbound webhook delivery (webhooks.md §3.6): renders, Standard-Webhooks-signs, and POSTs through the
/// SSRF-hardened <c>egress-allowlisted</c> client. The first attempt runs inline (fast path); the retry/dead-letter
/// loop is driven by the delivery worker (§3.7).
/// </summary>
public interface IOutboundWebhookDispatcher
{
    /// <summary>Fan-out: enqueue + attempt #1 for every enabled endpoint subscribed to the event.</summary>
    Task<Result<IReadOnlyList<OutboundEnqueueResult>>> EnqueueForEventAsync(
        Guid broadcasterId,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct = default
    );

    /// <summary>Enqueue + attempt a single explicit delivery to one endpoint (the send_webhook action path).</summary>
    Task<Result<OutboundEnqueueResult>> EnqueueForEndpointAsync(
        Guid broadcasterId,
        Guid endpointId,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct = default
    );

    /// <summary>Performs ONE attempt for an existing pending/failed delivery (re-signs with both secrets).</summary>
    Task<Result<WebhookDeliveryStatus>> AttemptDeliveryAsync(
        OutboundWebhookDelivery delivery,
        CancellationToken ct = default
    );

    /// <summary>
    /// Sends ONE signed test delivery and stores its outcome. It is never retried and never changes the endpoint's
    /// failure count, and it also works on a switched-off endpoint, so a repaired receiver can be checked first.
    /// Refused with EGRESS_NOT_ALLOWED when the host is not on the approved list.
    /// </summary>
    Task<Result<OutboundWebhookDelivery>> SendTestAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Replays <paramref name="original"/>: creates and sends a genuinely NEW delivery row (fresh id, fresh
    /// <c>WebhookMessageId</c>, attempt #1) carrying the exact <c>RenderedBody</c> the original attempt sent —
    /// never re-rendered from the current template. <paramref name="original"/> itself is never mutated.
    /// Refused with NOT_FOUND if the endpoint has been deleted, or ENDPOINT_DISABLED if it is currently
    /// disabled — a replay must never appear to succeed while sending nowhere.
    /// </summary>
    Task<Result<OutboundWebhookDelivery>> ReplayDeliveryAsync(
        OutboundWebhookDelivery original,
        CancellationToken ct = default
    );
}
