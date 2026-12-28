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

using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Domain.Webhooks.Events;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Webhooks;

/// <summary>
/// Outbound webhook delivery (webhooks.md §3.6). Renders the body, Standard-Webhooks-signs with BOTH the current
/// and rotation secrets, and POSTs through the SSRF-hardened <c>egress-allowlisted</c> client (resolve-then-pin,
/// https-only, no redirects). A 2xx delivers and resets the failure counter; otherwise the attempt is scheduled
/// for retry (exponential backoff) and the endpoint auto-disables after the failure threshold.
/// (Deferred — documented: the spec's IIdempotencyGuard does not exist; the per-send webhook-id is the dedupe.)
/// </summary>
public sealed class OutboundWebhookDispatcher(
    IApplicationDbContext db,
    ITokenProtector tokenProtector,
    IOutboundWebhookSigner signer,
    IWebhookBodyTemplateRenderer bodyTemplateRenderer,
    IHttpClientFactory httpClientFactory,
    IEventBus eventBus,
    TimeProvider clock
) : IOutboundWebhookDispatcher
{
    /// <summary>The event type a test delivery carries; it is not in the catalogue, so no real event has it.</summary>
    public const string TestEventType = "webhook.test";

    private const int AutoDisableThreshold = 20;

    public async Task<Result<IReadOnlyList<OutboundEnqueueResult>>> EnqueueForEventAsync(
        Guid broadcasterId,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct = default
    )
    {
        List<OutboundWebhookEndpoint> enabled = await db
            .OutboundWebhookEndpoints.Where(e =>
                e.BroadcasterId == broadcasterId && e.IsEnabled && e.DeletedAt == null
            )
            .ToListAsync(ct);

        List<OutboundEnqueueResult> results = [];
        foreach (OutboundWebhookEndpoint endpoint in enabled.Where(e => Subscribes(e, eventType)))
            results.Add(await EnqueueOneAsync(endpoint, eventType, variables, journalEventId, ct));
        return Result.Success<IReadOnlyList<OutboundEnqueueResult>>(results);
    }

    public async Task<Result<OutboundEnqueueResult>> EnqueueForEndpointAsync(
        Guid broadcasterId,
        Guid endpointId,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await db.OutboundWebhookEndpoints.FirstOrDefaultAsync(
            e => e.Id == endpointId && e.BroadcasterId == broadcasterId && e.DeletedAt == null,
            ct
        );
        if (endpoint is null)
            return Result.Failure<OutboundEnqueueResult>("Endpoint not found.", "NOT_FOUND");
        return Result.Success(
            await EnqueueOneAsync(endpoint, eventType, variables, journalEventId, ct)
        );
    }

    public async Task<Result<WebhookDeliveryStatus>> AttemptDeliveryAsync(
        OutboundWebhookDelivery delivery,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await db.OutboundWebhookEndpoints.FirstOrDefaultAsync(
            e => e.Id == delivery.EndpointId && e.DeletedAt == null,
            ct
        );
        if (endpoint is null)
        {
            // Closed, or the retry drain would pick it up again for ever.
            Refuse(delivery, "Endpoint not found.");
            await db.SaveChangesAsync(ct);
            return Result.Failure<WebhookDeliveryStatus>("Endpoint not found.", "NOT_FOUND");
        }
        WebhookDeliveryStatus status = await AttemptCoreAsync(endpoint, delivery, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(status);
    }

    public async Task<Result<OutboundWebhookDelivery>> SendTestAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await db.OutboundWebhookEndpoints.FirstOrDefaultAsync(
            e => e.Id == endpointId && e.BroadcasterId == broadcasterId && e.DeletedAt == null,
            ct
        );
        if (endpoint is null)
            return Result.Failure<OutboundWebhookDelivery>("Endpoint not found.", "NOT_FOUND");

        Result<Guid> approvedHost = await EgressHostAllowlist.CheckAsync(
            db,
            broadcasterId,
            endpoint.Fqdn,
            ct
        );
        if (approvedHost.IsFailure)
            return approvedHost.ToTyped<OutboundWebhookDelivery>();

        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase)
        {
            ["event.id"] = Guid.CreateVersion7().ToString(),
            ["event.type"] = TestEventType,
            ["event.occurred_at"] = clock.GetUtcNow().ToString("O"),
            ["event.broadcaster_id"] = broadcasterId.ToString(),
        };
        OutboundWebhookDelivery delivery = await BuildDeliveryAsync(
            endpoint,
            TestEventType,
            variables,
            null,
            ct
        );
        if (delivery.Status == WebhookDeliveryStatus.Pending)
        {
            bool delivered = await PostAsync(endpoint, delivery, ct);
            delivery.Status = delivered switch
            {
                true => WebhookDeliveryStatus.Delivered,
                false => WebhookDeliveryStatus.Failed,
            };
        }

        // Stored only now, with no retry time: a pending or due row would make the drain send the test again.
        db.OutboundWebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync(CancellationToken.None);
        return Result.Success(delivery);
    }

    public async Task<Result<OutboundWebhookDelivery>> ReplayDeliveryAsync(
        OutboundWebhookDelivery original,
        CancellationToken ct = default
    )
    {
        // IgnoreQueryFilters: an admin replay must be able to see (and correctly REJECT against) an endpoint
        // that has since been soft-deleted — the default tenant filter would make it look like NOT_FOUND for
        // the right reason but the wrong query, and a future tenant-scoped caller here would silently pass.
        OutboundWebhookEndpoint? endpoint = await db
            .OutboundWebhookEndpoints.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == original.EndpointId, ct);
        if (endpoint is null || endpoint.DeletedAt is not null)
            return Result.Failure<OutboundWebhookDelivery>("Endpoint not found.", "NOT_FOUND");
        if (!endpoint.IsEnabled)
            return Result.Failure<OutboundWebhookDelivery>(
                "Endpoint is disabled. Re-enable it before replaying a delivery.",
                "ENDPOINT_DISABLED"
            );

        // A genuinely NEW row — the original attempt this replays is never touched. Same exact bytes as the
        // original send (not re-rendered from the current template), fresh WebhookMessageId (a real new send,
        // not a retry of the same wire message), attempt #1 of its own lineage.
        OutboundWebhookDelivery replay = new()
        {
            BroadcasterId = original.BroadcasterId,
            EndpointId = original.EndpointId,
            WebhookMessageId = Guid.CreateVersion7(),
            JournalEventId = original.JournalEventId,
            EventType = original.EventType,
            RenderedBody = original.RenderedBody,
            Attempt = 1,
            Status = WebhookDeliveryStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.OutboundWebhookDeliveries.Add(replay);
        await db.SaveChangesAsync(ct);

        await AttemptCoreAsync(endpoint, replay, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(replay);
    }

    private async Task<OutboundEnqueueResult> EnqueueOneAsync(
        OutboundWebhookEndpoint endpoint,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct
    )
    {
        OutboundWebhookDelivery delivery = await BuildDeliveryAsync(
            endpoint,
            eventType,
            variables,
            journalEventId,
            ct
        );
        db.OutboundWebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);
        if (delivery.Status == WebhookDeliveryStatus.Failed)
            return new(endpoint.Id, delivery.WebhookMessageId, delivery.Id, delivery.Status);

        await eventBus.PublishAsync(
            new OutboundWebhookEnqueuedEvent
            {
                BroadcasterId = endpoint.BroadcasterId,
                OutboundEndpointId = endpoint.Id,
                WebhookMessageId = delivery.WebhookMessageId,
                EventType = eventType,
                JournalEventId = journalEventId,
            },
            ct
        );

        WebhookDeliveryStatus status = await AttemptCoreAsync(endpoint, delivery, ct);
        await db.SaveChangesAsync(ct);
        return new(endpoint.Id, delivery.WebhookMessageId, delivery.Id, status);
    }

    /// <summary>Attempt #1 with its rendered body, not stored yet: pending, or failed when the template is broken.</summary>
    private async Task<OutboundWebhookDelivery> BuildDeliveryAsync(
        OutboundWebhookEndpoint endpoint,
        string eventType,
        IReadOnlyDictionary<string, string> variables,
        Guid? journalEventId,
        CancellationToken ct
    )
    {
        OutboundWebhookDelivery delivery = new()
        {
            BroadcasterId = endpoint.BroadcasterId,
            EndpointId = endpoint.Id,
            WebhookMessageId = Guid.CreateVersion7(),
            JournalEventId = journalEventId,
            EventType = eventType,
            RenderedBody = string.Empty,
            Attempt = 1,
            Status = WebhookDeliveryStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        try
        {
            delivery.RenderedBody = await bodyTemplateRenderer.RenderAsync(
                endpoint.BodyTemplate,
                variables,
                endpoint.BodyIsJson,
                endpoint.BroadcasterId,
                ct
            );
        }
        catch (WebhookBodyTemplateInvalidJsonException ex)
        {
            // The template is declared as JSON but does not parse — a config problem, not a transport failure.
            // Endpoint create/update validates this up front, so reaching this means a bad template somehow
            // landed in storage anyway. Fail the delivery honestly with the reason instead of silently falling
            // back to the unescaped plain-text path (S-WEBHOOK-JSON-FALLBACK).
            delivery.Status = WebhookDeliveryStatus.Failed;
            delivery.Error = ex.Message;
        }
        return delivery;
    }

    /// <summary>Closes a delivery that may not be sent: no request, no retry, no failure on the endpoint's count.</summary>
    private static WebhookDeliveryStatus Refuse(OutboundWebhookDelivery delivery, string? reason)
    {
        delivery.Status = WebhookDeliveryStatus.DeadLetter;
        delivery.NextRetryAt = null;
        delivery.Error = reason;
        return WebhookDeliveryStatus.DeadLetter;
    }

    private async Task<WebhookDeliveryStatus> AttemptCoreAsync(
        OutboundWebhookEndpoint endpoint,
        OutboundWebhookDelivery delivery,
        CancellationToken ct
    )
    {
        // S099b: a delivery can still be sitting Failed/due-for-retry at the moment its endpoint crosses the
        // auto-disable threshold (e.g. a sibling delivery tipped the counter first). Dead-letter the straggler
        // instead of sending — a disabled endpoint must never receive another attempt.
        if (!endpoint.IsEnabled)
            return Refuse(delivery, "Endpoint is disabled.");

        Result<Guid> approvedHost = await EgressHostAllowlist.CheckAsync(
            db,
            endpoint.BroadcasterId,
            endpoint.Fqdn,
            ct
        );
        if (approvedHost.IsFailure)
            return Refuse(delivery, approvedHost.ErrorMessage);

        bool delivered = await PostAsync(endpoint, delivery, ct);
        return await ApplyOutcomeAsync(endpoint, delivery, delivered, ct);
    }

    /// <summary>
    /// Sends one request and writes the answer on the delivery; true on a 2xx. The caller has checked the host. A
    /// canceled caller is no answer: it throws, and the stored row stays due for the retry drain.
    /// </summary>
    private async Task<bool> PostAsync(
        OutboundWebhookEndpoint endpoint,
        OutboundWebhookDelivery delivery,
        CancellationToken ct
    )
    {
        List<byte[]> secrets = await UnwrapSecretsAsync(endpoint, ct);
        byte[] body = Encoding.UTF8.GetBytes(delivery.RenderedBody);

        int? responseCode = null;
        string? error = null;
        Stopwatch stopwatch = Stopwatch.StartNew();
        if (secrets.Count == 0)
        {
            error = "Signing secret could not be decrypted.";
        }
        else
        {
            try
            {
                using HttpResponseMessage response = await SendAsync(
                    endpoint,
                    delivery,
                    body,
                    secrets,
                    ct
                );
                responseCode = (int)response.StatusCode;
                if (!response.IsSuccessStatusCode)
                    error = $"Non-success status {responseCode}.";
            }
            catch (Exception ex)
                when (ex is HttpRequestException or TaskCanceledException
                    && !ct.IsCancellationRequested
                )
            {
                error = ex.Message; // transport error — scrubbed to the message only
            }
        }
        stopwatch.Stop();

        delivery.ResponseCode = responseCode;
        delivery.DurationMs = (int)stopwatch.ElapsedMilliseconds;
        delivery.Error = error;
        return error is null;
    }

    private async Task<HttpResponseMessage> SendAsync(
        OutboundWebhookEndpoint endpoint,
        OutboundWebhookDelivery delivery,
        byte[] body,
        IReadOnlyList<byte[]> secrets,
        CancellationToken ct
    )
    {
        WebhookSignatureHeaders signature = signer.Sign(
            delivery.WebhookMessageId.ToString(),
            clock.GetUtcNow().ToUnixTimeSeconds(),
            body,
            secrets
        );

        // Fail-closed backstop: build the URL only if the stored path keeps it on the allowlisted host. Creation
        // already validates this, so a mismatch here means tampered data — refuse to deliver. HttpRequestException
        // is caught by the caller and recorded as a delivery failure.
        if (!OutboundWebhookTargetUrl.TryBuild(endpoint.Fqdn, endpoint.Path, out Uri? target))
            throw new HttpRequestException(
                "Delivery URL host does not match the allowlisted endpoint."
            );

        HttpRequestMessage request = new(HttpMethod.Post, target)
        {
            Content = new ByteArrayContent(body),
        };
        // Tell the receiver what we actually sent. `BodyIsJson` decides whether the body was rendered
        // through JSON-aware substitution or the plain-text path, so labelling a plain body
        // "application/json" would be a lie the receiver acts on — it would try to parse it and fail.
        request.Content.Headers.ContentType = new(
            endpoint.BodyIsJson ? "application/json" : "text/plain"
        );
        request.Headers.TryAddWithoutValidation("webhook-id", signature.WebhookId);
        request.Headers.TryAddWithoutValidation("webhook-timestamp", signature.Timestamp);
        request.Headers.TryAddWithoutValidation("webhook-signature", signature.Signature);
        if (endpoint.CustomHeadersJson is not null)
            foreach (
                KeyValuePair<string, string> header in JsonConvert.DeserializeObject<
                    Dictionary<string, string>
                >(endpoint.CustomHeadersJson) ?? []
            )
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);

        return await httpClientFactory.CreateClient(EgressHttpClient.Name).SendAsync(request, ct);
    }

    private async Task<WebhookDeliveryStatus> ApplyOutcomeAsync(
        OutboundWebhookEndpoint endpoint,
        OutboundWebhookDelivery delivery,
        bool delivered,
        CancellationToken ct
    )
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        endpoint.LastDeliveryAt = now;

        if (delivered)
        {
            endpoint.ConsecutiveFailureCount = 0;
            endpoint.LastSuccessAt = now;
            delivery.Status = WebhookDeliveryStatus.Delivered;
            delivery.NextRetryAt = null;
        }
        else
        {
            endpoint.ConsecutiveFailureCount++;
            if (endpoint.ConsecutiveFailureCount >= AutoDisableThreshold)
            {
                endpoint.IsEnabled = false;
                endpoint.DisabledAt = now;
                endpoint.DisabledReason = "Too many consecutive delivery failures.";
                delivery.Status = WebhookDeliveryStatus.DeadLetter;
                delivery.NextRetryAt = null;
            }
            else
            {
                delivery.Status = WebhookDeliveryStatus.Failed;
                delivery.NextRetryAt = now.Add(
                    OutboundWebhookBackoffPolicy.ComputeDelay(delivery.Attempt)
                );
            }
        }

        // Stored before anything else can fail or cancel: a delivery that arrived must never look unsent.
        await db.SaveChangesAsync(CancellationToken.None);

        if (!endpoint.IsEnabled)
            await eventBus.PublishAsync(
                new OutboundWebhookAutoDisabledEvent
                {
                    BroadcasterId = endpoint.BroadcasterId,
                    OutboundEndpointId = endpoint.Id,
                    ConsecutiveFailureCount = endpoint.ConsecutiveFailureCount,
                    Reason = "consecutive_failures",
                },
                ct
            );

        await eventBus.PublishAsync(
            new OutboundWebhookAttemptedEvent
            {
                BroadcasterId = endpoint.BroadcasterId,
                OutboundEndpointId = endpoint.Id,
                WebhookMessageId = delivery.WebhookMessageId,
                Attempt = delivery.Attempt,
                Status = delivery.Status,
                ResponseCode = delivery.ResponseCode,
                NextRetryAt = delivery.NextRetryAt,
            },
            ct
        );
        return delivery.Status;
    }

    private async Task<List<byte[]>> UnwrapSecretsAsync(
        OutboundWebhookEndpoint endpoint,
        CancellationToken ct
    )
    {
        TokenProtectionContext context = new(
            endpoint.BroadcasterId.ToString(),
            "webhook:out",
            endpoint.Id.ToString()
        );
        List<byte[]> secrets = [];
        string? primary = await tokenProtector.TryUnprotectAsync(
            endpoint.SigningSecretEnvelope,
            context,
            ct
        );
        if (primary is not null)
            secrets.Add(Encoding.UTF8.GetBytes(primary));
        if (endpoint.SecondarySigningSecretEnvelope is not null)
        {
            string? secondary = await tokenProtector.TryUnprotectAsync(
                endpoint.SecondarySigningSecretEnvelope,
                context,
                ct
            );
            if (secondary is not null)
                secrets.Add(Encoding.UTF8.GetBytes(secondary));
        }
        return secrets;
    }

    private static bool Subscribes(OutboundWebhookEndpoint endpoint, string eventType)
    {
        // A delivery raises these itself, so sending them on would feed the next delivery without end.
        if (OutboundWebhookEventCatalogue.IsLifecycle(eventType))
            return false;

        List<string> subscribed =
            JsonConvert.DeserializeObject<List<string>>(endpoint.SubscribedEventTypesJson) ?? [];
        return subscribed.Contains(eventType)
            || (
                subscribed.Contains(OutboundWebhookEventCatalogue.Wildcard)
                && OutboundWebhookEventCatalogue.IsSubscribable(eventType)
            );
    }
}
