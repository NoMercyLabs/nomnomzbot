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

using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Webhooks.Enums;

namespace NomNomzBot.Application.DTOs.Webhooks;

/// <summary>An inbound webhook endpoint view (webhooks.md §4). Never exposes the verification secret — only a set/unset flag.</summary>
public sealed record InboundWebhookEndpointDto(
    Guid Id,
    string Name,
    WebhookAdapterKind Adapter,
    string IngestUrl,
    bool VerificationSecretSet,
    Guid? TargetPipelineId,
    string? TargetEventType,
    bool IsEnabled,
    DateTime? LastReceivedAt,
    long ReceiveCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    GenericInboundConfig? GenericConfig
)
{
    /// <summary>What a verified call runs: a command, an action or a pipeline. Null when none.</summary>
    public BindingTarget? Target { get; init; }
}

/// <summary>A buffered inbound webhook request the dispatcher hands to the adapter (webhooks.md §4). Raw bytes are exact.</summary>
public sealed record InboundWebhookRequest
{
    public required string Token { get; init; }
    public required string Method { get; init; }
    public required string ContentType { get; init; }
    public required IReadOnlyDictionary<string, string> Headers { get; init; }
    public required ReadOnlyMemory<byte> RawBody { get; init; }
    public required DateTime ReceivedAtUtc { get; init; }
    public required string RemoteIpHash { get; init; }
}

/// <summary>The verdict of an adapter's signature/secret check.</summary>
public sealed record WebhookVerification(bool IsValid, WebhookRejectReason? Reason);

/// <summary>The dispatcher's typed outcome (webhooks.md §4) — the controller maps <c>HttpStatus</c> to the response.</summary>
public sealed record InboundDispatchResult(
    bool Verified,
    bool WasDuplicate,
    Guid? JournalEventId,
    long StreamPosition,
    string EventType,
    WebhookRejectReason? RejectReason,
    int HttpStatus,
    Guid? ResolvedEndpointId,
    Guid? ResolvedBroadcasterId,
    WebhookAdapterKind? ResolvedAdapter
);

/// <summary>A normalized inbound event: the kind token, the dedupe id, and a flat variable bag (webhook.*/payload.*).</summary>
public sealed record ParsedInboundEvent(
    string Kind,
    string ProviderEventId,
    IReadOnlyDictionary<string, string> Variables
);

// ── Outbound endpoints (webhooks.md §3.5 / §4) ──

public sealed record OutboundWebhookEndpointDto(
    Guid Id,
    string Name,
    string Fqdn,
    string? Path,
    IReadOnlyList<string> SubscribedEventTypes,
    string? BodyTemplate,
    bool BodyIsJson,
    bool IsEnabled,
    int ConsecutiveFailureCount,
    DateTime? DisabledAt,
    string? DisabledReason,
    DateTime? LastDeliveryAt,
    DateTime? LastSuccessAt,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>Create result — carries the plaintext <c>whsec_</c> secret ONCE (never re-readable).</summary>
public sealed record OutboundWebhookEndpointCreatedDto(
    OutboundWebhookEndpointDto Endpoint,
    string SigningSecret
);

/// <summary>
/// One subscribable business event in the outbound webhook catalogue (webhooks.md §9). The <see cref="EventType"/>
/// is the exact journaled event-type discriminator an endpoint puts in its <c>SubscribedEventTypes</c> (or <c>*</c>
/// for all); <see cref="LabelKey"/> and <see cref="CategoryKey"/> are dashboard string-resource keys (no prose —
/// the dashboard owns the translated text). Webhook-lifecycle events are deliberately absent — they are deny-listed to
/// prevent self-amplification.
/// </summary>
public sealed record OutboundWebhookEventCatalogueEntry(
    string EventType,
    string LabelKey,
    string CategoryKey
);

public sealed record CreateOutboundWebhookRequest
{
    public required string Name { get; init; }

    /// <summary>Must match an enabled HttpEgressAllowlist (H.7) row for the tenant.</summary>
    public required string Fqdn { get; init; }
    public string? Path { get; init; }
    public required List<string> SubscribedEventTypes { get; init; }
    public string? BodyTemplate { get; init; }

    /// <summary>
    /// Whether <see cref="BodyTemplate"/> is authored as JSON (S-WEBHOOK-JSON-FALLBACK). Defaults to true — every
    /// delivery is sent with a hardcoded <c>Content-Type: application/json</c> today. When true, the template is
    /// validated as JSON at save time (rejected with the parse position on failure) and rendered through the
    /// JSON-safe leaf-substitution path; when false, it is a genuinely non-JSON body (form post, plain text) and
    /// always renders through the plain-text path, unvalidated.
    /// </summary>
    public bool BodyIsJson { get; init; } = true;
    public Dictionary<string, string>? CustomHeaders { get; init; }
    public bool IsEnabled { get; init; } = true;
}

public sealed record UpdateOutboundWebhookRequest
{
    public string? Name { get; init; }
    public List<string>? SubscribedEventTypes { get; init; }
    public string? BodyTemplate { get; init; }

    /// <summary>See <see cref="CreateOutboundWebhookRequest.BodyIsJson"/>. Null leaves the endpoint's current value unchanged.</summary>
    public bool? BodyIsJson { get; init; }
    public Dictionary<string, string>? CustomHeaders { get; init; }
    public bool? IsEnabled { get; init; }
}

public sealed record WebhookTestResultDto(
    bool Delivered,
    int? ResponseCode,
    int DurationMs,
    string? Error
);

/// <summary>The outcome of enqueuing one outbound delivery (webhooks.md §4).</summary>
public sealed record OutboundEnqueueResult(
    Guid EndpointId,
    Guid WebhookMessageId,
    long DeliveryId,
    WebhookDeliveryStatus Status
);

/// <summary>
/// One row of an outbound endpoint's delivery log (webhooks.md §5.1) — the visibility that makes a webhook
/// integration debuggable: which event, which attempt, the resulting status/HTTP code, and the next retry time.
/// The rendered request body is intentionally omitted (it can carry sensitive payload); use the receiver's own logs.
/// </summary>
public sealed record OutboundWebhookDeliveryDto(
    long Id,
    Guid EndpointId,
    string EventType,
    int Attempt,
    string Status,
    int? ResponseCode,
    int? DurationMs,
    DateTime? NextRetryAt,
    string? Error,
    DateTime CreatedAt
);

/// <summary>Generic / Standard-Webhooks adapter config (Zapier/IFTTT/Make/Stream Deck/custom).</summary>
public sealed record GenericInboundConfig(
    string? SignatureHeaderName,
    string? SignaturePrefix,
    string? SigningStringTemplate,
    string? TimestampHeaderName,
    string? SharedSecretBodyField,
    string EventKindJsonPath,
    string ProviderEventIdJsonPath
)
{
    /// <summary>
    /// Whether a call can pass the secret check. A named signature header means a signed call, which also needs
    /// the timestamp header; without one, the secret has to sit in a named body field.
    /// </summary>
    public bool HasCompleteVerificationMode() =>
        SignatureHeaderName switch
        {
            null => !string.IsNullOrWhiteSpace(SharedSecretBodyField),
            _ => !string.IsNullOrWhiteSpace(SignatureHeaderName)
                && !string.IsNullOrWhiteSpace(TimestampHeaderName),
        };
}

public sealed record CreateInboundWebhookRequest
{
    public required string Name { get; init; }
    public required WebhookAdapterKind Adapter { get; init; }

    /// <summary>The provider token / shared secret. AEAD-encrypted on store, never persisted in plaintext.</summary>
    public required string VerificationSecret { get; init; }
    public Guid? TargetPipelineId { get; init; }

    /// <summary>What a verified call runs. Wins over <see cref="TargetPipelineId"/>, which older clients still send.</summary>
    public BindingTarget? Target { get; init; }
    public string? TargetEventType { get; init; }
    public GenericInboundConfig? GenericConfig { get; init; }
    public bool IsEnabled { get; init; } = true;
}

public sealed record UpdateInboundWebhookRequest
{
    public string? Name { get; init; }

    /// <summary>When present, rotates (re-encrypts) the verification secret.</summary>
    public string? VerificationSecret { get; init; }
    public Guid? TargetPipelineId { get; init; }

    /// <summary>
    /// The target a verified call runs. Null leaves it unchanged (older clients keep working); a pipeline target
    /// with an empty id clears it. Wins over <see cref="TargetPipelineId"/>.
    /// </summary>
    public BindingTarget? Target { get; init; }
    public string? TargetEventType { get; init; }
    public GenericInboundConfig? GenericConfig { get; init; }
    public bool? IsEnabled { get; init; }
}
