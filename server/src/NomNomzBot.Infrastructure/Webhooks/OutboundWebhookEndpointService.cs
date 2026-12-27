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

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Webhooks;

/// <summary>
/// Outbound webhook endpoint CRUD (webhooks.md §3.5). Each endpoint pins to an enabled H.7 egress-allowlist row
/// (the SSRF boundary lives there, not here). The <c>whsec_</c> secret is minted, AEAD-sealed via the canonical
/// <see cref="ITokenProtector"/>, and revealed exactly once. Rotation keeps an overlap-valid secondary envelope so
/// the multi-sig signer accepts either during the window.
/// </summary>
public sealed class OutboundWebhookEndpointService(
    IApplicationDbContext db,
    ITokenProtector tokenProtector,
    ISubjectKeyService subjectKeys,
    TimeProvider clock,
    IEventBus eventBus,
    ITemplateHelperValidator templateHelperValidator,
    IOutboundWebhookDispatcher dispatcher,
    IPipelineStepReferenceScanner stepReferences
) : IOutboundWebhookEndpointService
{
    private const string Provider = "webhook:out";

    public Result<IReadOnlyList<OutboundWebhookEventCatalogueEntry>> GetEventCatalogue() =>
        Result.Success(OutboundWebhookEventCatalogue.Entries);

    public async Task<Result<PagedList<OutboundWebhookEndpointDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<OutboundWebhookEndpoint> query = db.OutboundWebhookEndpoints.Where(e =>
            e.BroadcasterId == broadcasterId && e.DeletedAt == null
        );
        int total = await query.CountAsync(ct);
        List<OutboundWebhookEndpoint> rows = await query
            .OrderByDescending(e => e.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<OutboundWebhookEndpointDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<OutboundWebhookEndpointDto>> GetAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        return (endpoint is null) switch
        {
            true => Result.Failure<OutboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND"),
            false => Result.Success(ToDto(endpoint)),
        };
    }

    public async Task<Result<PagedList<OutboundWebhookDeliveryDto>>> ListDeliveriesAsync(
        Guid broadcasterId,
        Guid endpointId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        // Confirm the endpoint exists under this tenant first, so a bad/foreign id is a clean NOT_FOUND rather
        // than an empty page that hides whether the endpoint or just its history is missing.
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<PagedList<OutboundWebhookDeliveryDto>>(
                "Endpoint not found.",
                "NOT_FOUND"
            );

        IQueryable<OutboundWebhookDelivery> query = db.OutboundWebhookDeliveries.Where(d =>
            d.BroadcasterId == broadcasterId && d.EndpointId == endpointId
        );
        int total = await query.CountAsync(ct);
        List<OutboundWebhookDelivery> rows = await query
            .OrderByDescending(d => d.Id) // append-only bigint id — newest attempt first
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<OutboundWebhookDeliveryDto>(
                [.. rows.Select(ToDeliveryDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    private static OutboundWebhookDeliveryDto ToDeliveryDto(OutboundWebhookDelivery d) =>
        new(
            d.Id,
            d.EndpointId,
            d.EventType,
            d.Attempt,
            d.Status.ToString(),
            d.ResponseCode,
            d.DurationMs,
            d.NextRetryAt,
            d.Error,
            d.CreatedAt
        );

    public async Task<Result<OutboundWebhookEndpointCreatedDto>> CreateAsync(
        Guid broadcasterId,
        Guid actorUserId,
        CreateOutboundWebhookRequest request,
        CancellationToken ct = default
    )
    {
        Result<Guid> approvedHost = await EgressHostAllowlist.CheckAsync(
            db,
            broadcasterId,
            request.Fqdn,
            ct
        );
        if (approvedHost.IsFailure)
            return approvedHost.ToTyped<OutboundWebhookEndpointCreatedDto>();

        // The path must not be able to redirect the delivery off the allowlisted host (authority hijack).
        if (!OutboundWebhookTargetUrl.TryBuild(request.Fqdn, request.Path, out _))
            return Result.Failure<OutboundWebhookEndpointCreatedDto>(
                "Path must keep the request on the allowlisted host (no host, userinfo, or scheme override).",
                "INVALID_PATH"
            );

        // Every subscribed type must be a real catalogue event (or '*'); webhook-lifecycle types are refused (§9).
        Result subscription = ValidateSubscribedEventTypes(request.SubscribedEventTypes);
        if (subscription.IsFailure)
            return Result.Failure<OutboundWebhookEndpointCreatedDto>(
                subscription.ErrorMessage,
                subscription.ErrorCode
            );

        // A JSON-declared body template must actually parse, or the author gets a silent downgrade to the
        // unescaped plain-text render path at delivery time (S-WEBHOOK-JSON-FALLBACK). Caught here, at save
        // time, with the parse position, while the author is present to fix it.
        string? bodyTemplate = EmptyAsNone(request.BodyTemplate);
        Result bodyTemplateValidation = ValidateBodyTemplate(bodyTemplate, request.BodyIsJson);
        if (bodyTemplateValidation.IsFailure)
            return Result.Failure<OutboundWebhookEndpointCreatedDto>(
                bodyTemplateValidation.ErrorMessage,
                bodyTemplateValidation.ErrorCode
            );

        DateTime now = clock.GetUtcNow().UtcDateTime;
        OutboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = broadcasterId,
            Name = request.Name,
            Fqdn = request.Fqdn.ToLowerInvariant(),
            HttpEgressAllowlistId = approvedHost.Value,
            Path = request.Path,
            SubscribedEventTypesJson = JsonConvert.SerializeObject(request.SubscribedEventTypes),
            BodyTemplate = bodyTemplate,
            BodyIsJson = request.BodyIsJson,
            CustomHeadersJson = (request.CustomHeaders is null) switch
            {
                true => null,
                false => JsonConvert.SerializeObject(request.CustomHeaders),
            },
            IsEnabled = request.IsEnabled,
            ConsecutiveFailureCount = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };
        string secret = MintSecret();
        await SealPrimaryAsync(endpoint, secret, broadcasterId, ct);
        db.OutboundWebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "created", ct);
        return Result.Success(new OutboundWebhookEndpointCreatedDto(ToDto(endpoint), secret));
    }

    public async Task<Result<OutboundWebhookEndpointDto>> UpdateAsync(
        Guid broadcasterId,
        Guid endpointId,
        UpdateOutboundWebhookRequest request,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<OutboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND");

        // Checked before any field changes; an endpoint that is already on stays editable.
        bool turnsOn = request.IsEnabled is true && !endpoint.IsEnabled;
        if (turnsOn)
        {
            Result<Guid> approvedHost = await CheckHostAsync(endpoint, ct);
            if (approvedHost.IsFailure)
                return approvedHost.ToTyped<OutboundWebhookEndpointDto>();
        }

        if (request.Name is not null)
            endpoint.Name = request.Name;
        if (request.SubscribedEventTypes is not null)
        {
            Result subscription = ValidateSubscribedEventTypes(request.SubscribedEventTypes);
            if (subscription.IsFailure)
                return Result.Failure<OutboundWebhookEndpointDto>(
                    subscription.ErrorMessage,
                    subscription.ErrorCode
                );
            endpoint.SubscribedEventTypesJson = JsonConvert.SerializeObject(
                request.SubscribedEventTypes
            );
        }
        bool effectiveBodyIsJson = request.BodyIsJson ?? endpoint.BodyIsJson;
        string? effectiveBodyTemplate = EmptyAsNone(request.BodyTemplate ?? endpoint.BodyTemplate);
        Result bodyTemplateValidation = ValidateBodyTemplate(
            effectiveBodyTemplate,
            effectiveBodyIsJson
        );
        if (bodyTemplateValidation.IsFailure)
            return Result.Failure<OutboundWebhookEndpointDto>(
                bodyTemplateValidation.ErrorMessage,
                bodyTemplateValidation.ErrorCode
            );

        endpoint.BodyTemplate = effectiveBodyTemplate;
        if (request.BodyIsJson is { } bodyIsJson)
            endpoint.BodyIsJson = bodyIsJson;
        if (request.CustomHeaders is not null)
            endpoint.CustomHeadersJson = JsonConvert.SerializeObject(request.CustomHeaders);
        if (turnsOn)
            TurnOn(endpoint);
        else if (request.IsEnabled is false)
            endpoint.IsEnabled = false;

        endpoint.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "updated", ct);
        return Result.Success(ToDto(endpoint));
    }

    public async Task<Result<OutboundWebhookEndpointCreatedDto>> RotateSecretAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<OutboundWebhookEndpointCreatedDto>(
                "Endpoint not found.",
                "NOT_FOUND"
            );

        // Overlap: the current primary becomes the secondary; a fresh primary is minted.
        endpoint.SecondarySigningSecretEnvelope = endpoint.SigningSecretEnvelope;
        string secret = MintSecret();
        await SealPrimaryAsync(endpoint, secret, broadcasterId, ct);
        endpoint.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "updated", ct);
        return Result.Success(new OutboundWebhookEndpointCreatedDto(ToDto(endpoint), secret));
    }

    public async Task<Result<OutboundWebhookEndpointDto>> ReenableAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<OutboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND");

        Result<Guid> approvedHost = await CheckHostAsync(endpoint, ct);
        if (approvedHost.IsFailure)
            return approvedHost.ToTyped<OutboundWebhookEndpointDto>();

        TurnOn(endpoint);
        endpoint.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "updated", ct);
        return Result.Success(ToDto(endpoint));
    }

    private Task<Result<Guid>> CheckHostAsync(
        OutboundWebhookEndpoint endpoint,
        CancellationToken ct
    ) => EgressHostAllowlist.CheckAsync(db, endpoint.BroadcasterId, endpoint.Fqdn, ct);

    /// <summary>An empty template is no template: the delivery then sends the event's own values.</summary>
    private static string? EmptyAsNone(string? template) =>
        string.IsNullOrWhiteSpace(template) ? null : template;

    // A fresh start: a failure count left over from before would switch the endpoint off again too early.
    private static void TurnOn(OutboundWebhookEndpoint endpoint)
    {
        endpoint.IsEnabled = true;
        endpoint.ConsecutiveFailureCount = 0;
        endpoint.DisabledAt = null;
        endpoint.DisabledReason = null;
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure("Endpoint not found.", "NOT_FOUND");
        endpoint.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "deleted", ct);
        return Result.Success();
    }

    /// <summary>
    /// Counts what deleting the endpoint costs: pipeline <c>endpoint</c> steps that name it (by id or encoded id),
    /// every stored delivery row, and the deliveries still waiting to be sent or retried.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetBlastRadiusAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        bool exists = await db.OutboundWebhookEndpoints.AnyAsync(
            e => e.BroadcasterId == broadcasterId && e.Id == endpointId && e.DeletedAt == null,
            ct
        );
        if (!exists)
            return Result.Failure<BlastRadiusDto>("Endpoint not found.", "NOT_FOUND");

        Result<PipelineStepReferenceScan> scan = await stepReferences.ScanAsync(
            broadcasterId,
            ["endpoint"],
            [endpointId.ToString(), OwnedIdCodec.Encode(endpointId)],
            ct: ct
        );
        if (scan.IsFailure)
            return Result.Failure<BlastRadiusDto>(
                scan.ErrorMessage ?? "The reference scan failed.",
                scan.ErrorCode ?? "SCAN_FAILED"
            );

        IQueryable<OutboundWebhookDelivery> deliveries = db.OutboundWebhookDeliveries.Where(d =>
            d.BroadcasterId == broadcasterId && d.EndpointId == endpointId
        );
        int total = await deliveries.CountAsync(ct);
        int pending = await deliveries.CountAsync(
            d =>
                d.Status == WebhookDeliveryStatus.Pending
                || (d.Status == WebhookDeliveryStatus.Failed && d.NextRetryAt != null),
            ct
        );

        List<BlastRadiusCategoryDto> categories = [];
        if (scan.Value.MatchCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    scan.Value.MatchCount,
                    scan.Value.PipelineNames
                )
            );
        if (total > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.WebhookDeliveries, total, [])
            );
        if (pending > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PendingWebhookDeliveries,
                    pending,
                    []
                )
            );

        return Result.Success(new BlastRadiusDto(categories, scan.Value.IsMinimum));
    }

    public async Task<Result<WebhookTestResultDto>> SendTestAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        Result<OutboundWebhookDelivery> test = await dispatcher.SendTestAsync(
            broadcasterId,
            endpointId,
            ct
        );
        if (test.IsFailure)
            return test.ToTyped<WebhookTestResultDto>();

        OutboundWebhookDelivery delivery = test.Value;
        return Result.Success(
            new WebhookTestResultDto(
                delivery.Status == WebhookDeliveryStatus.Delivered,
                delivery.ResponseCode,
                delivery.DurationMs ?? 0,
                delivery.Error
            )
        );
    }

    public async Task<Result<OutboundWebhookDeliveryDto>> RetryDeliveryAsync(
        Guid broadcasterId,
        Guid endpointId,
        long deliveryId,
        CancellationToken ct = default
    )
    {
        OutboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<OutboundWebhookDeliveryDto>("Endpoint not found.", "NOT_FOUND");

        OutboundWebhookDelivery? delivery = await db.OutboundWebhookDeliveries.FirstOrDefaultAsync(
            d =>
                d.Id == deliveryId
                && d.EndpointId == endpointId
                && d.BroadcasterId == broadcasterId,
            ct
        );
        if (delivery is null)
            return Result.Failure<OutboundWebhookDeliveryDto>("Delivery not found.", "NOT_FOUND");

        // Re-enabling is a separate, explicit action (ReenableAsync) — a manual retry against a disabled
        // endpoint is refused with a clear reason rather than silently dead-lettering the attempt.
        if (!endpoint.IsEnabled)
            return Result.Failure<OutboundWebhookDeliveryDto>(
                "Endpoint is disabled. Re-enable it before retrying a delivery.",
                "ENDPOINT_DISABLED"
            );

        // A retry APPENDS a new delivery row; it never rewrites the original attempt. Bumping Attempt on the
        // existing row overwrote the outcome the operator is looking at — the failed status, response code and
        // timestamp that made them press retry in the first place — so a delivery log could never show what
        // actually happened, only its latest state. Same rule the admin replay path follows.
        Result<OutboundWebhookDelivery> replay = await dispatcher.ReplayDeliveryAsync(delivery, ct);
        if (replay.IsFailure)
            return Result.Failure<OutboundWebhookDeliveryDto>(
                replay.ErrorMessage,
                replay.ErrorCode
            );
        return Result.Success(ToDeliveryDto(replay.Value));
    }

    /// <summary>E5 dashboard live-sync: fired after every successful write so other open dashboards refetch.</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        Guid endpointId,
        string action,
        CancellationToken ct
    ) =>
        eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "webhooks",
                EntityId = endpointId.ToString(),
                Action = action,
            },
            ct
        );

    /// <summary>
    /// Rejects a subscription list that names an unknown or webhook-lifecycle event type (webhooks.md §9). <c>*</c> is
    /// always allowed (it means "all catalogue events" and never matches a lifecycle type). The lifecycle check runs
    /// first so a deny-listed type gets the precise "not subscribable" reason instead of a generic "unknown".
    /// </summary>
    private static Result ValidateSubscribedEventTypes(IReadOnlyList<string> eventTypes)
    {
        foreach (string eventType in eventTypes)
        {
            if (eventType == OutboundWebhookEventCatalogue.Wildcard)
                continue;
            if (OutboundWebhookEventCatalogue.IsLifecycle(eventType))
                return Result.Failure(
                    $"Event type '{eventType}' is not subscribable — webhook-lifecycle events are deny-listed to prevent self-amplification.",
                    "VALIDATION_FAILED"
                );
            if (!OutboundWebhookEventCatalogue.IsSubscribable(eventType))
                return Result.Failure(
                    $"Unknown event type '{eventType}'. Subscribe only to types from the event catalogue (or '*').",
                    "VALIDATION_FAILED"
                );
        }
        return Result.Success();
    }

    /// <summary>
    /// Validates a body template on both axes required to save (S042c, S-WEBHOOK-JSON-FALLBACK): every
    /// <c>{{helper}}</c> placeholder must name a real key from <see cref="TemplateHelperContext.Webhook"/>
    /// (an unknown key like <c>{{user.nmae}}</c> would otherwise render as nothing on a live delivery,
    /// silently), and a JSON-declared template must actually parse. Both are checked at save time, with
    /// the author present to fix it, rather than failing quietly at delivery time.
    /// </summary>
    /// <summary>
    /// Validates a body template the SAME WAY <see cref="WebhookBodyTemplateRenderer"/> renders it, which
    /// is the only way the two can agree.
    /// <para>
    /// A JSON body is parsed FIRST and its helper keys are then checked on the string LEAVES only. Running
    /// the helper validator over the raw JSON text instead reads structural braces as placeholders — for
    /// <c>{"broken": [1, 2,}</c> it reports an unknown helper named <c>"broken": [1, 2,</c> and the author
    /// never learns their JSON is malformed. A non-JSON body has no structure to respect, so its whole text
    /// is validated.
    /// </para>
    /// </summary>
    private Result ValidateBodyTemplate(string? bodyTemplate, bool bodyIsJson)
    {
        if (bodyTemplate is null)
            return Result.Success();

        if (!bodyIsJson)
            return templateHelperValidator.Validate(bodyTemplate, TemplateHelperContext.Webhook);

        JToken parsed;
        try
        {
            parsed = JToken.Parse(bodyTemplate);
        }
        catch (JsonReaderException ex)
        {
            return Result.Failure(
                $"Body template is declared as JSON but does not parse: {ex.Message}",
                "INVALID_JSON_BODY_TEMPLATE"
            );
        }

        IEnumerable<JToken> tokens = parsed switch
        {
            JContainer container => container.DescendantsAndSelf(),
            _ => [parsed],
        };
        foreach (JToken leaf in tokens)
        {
            if (leaf.Type is not JTokenType.String)
                continue;

            Result leafValidation = templateHelperValidator.Validate(
                leaf.Value<string>(),
                TemplateHelperContext.Webhook
            );
            if (leafValidation.IsFailure)
                return leafValidation;
        }

        return Result.Success();
    }

    private Task<OutboundWebhookEndpoint?> FindAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct
    ) =>
        db.OutboundWebhookEndpoints.FirstOrDefaultAsync(
            e => e.Id == endpointId && e.BroadcasterId == broadcasterId && e.DeletedAt == null,
            ct
        );

    private async Task SealPrimaryAsync(
        OutboundWebhookEndpoint endpoint,
        string secret,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        endpoint.SigningSecretEnvelope = await tokenProtector.ProtectAsync(
            secret,
            new(broadcasterId.ToString(), Provider, endpoint.Id.ToString()),
            ct
        );
        endpoint.EncryptionKeyId = await ResolveKeyIdAsync(broadcasterId, ct);
    }

    private async Task<Guid> ResolveKeyIdAsync(Guid broadcasterId, CancellationToken ct)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Provider}:{broadcasterId}"));
        Guid subjectUserId = new(hash.AsSpan(0, 16));
        string subjectIdHash = Convert.ToHexStringLower(hash);
        Result<Guid> keyId = await subjectKeys.GetOrCreateSubjectKeyAsync(
            subjectUserId,
            subjectIdHash,
            ct
        );
        return keyId.IsSuccess ? keyId.Value : Guid.Empty;
    }

    private static string MintSecret() =>
        "whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));

    private static OutboundWebhookEndpointDto ToDto(OutboundWebhookEndpoint e) =>
        new(
            e.Id,
            e.Name,
            e.Fqdn,
            e.Path,
            JsonConvert.DeserializeObject<List<string>>(e.SubscribedEventTypesJson) ?? [],
            e.BodyTemplate,
            e.BodyIsJson,
            e.IsEnabled,
            e.ConsecutiveFailureCount,
            e.DisabledAt,
            e.DisabledReason,
            e.LastDeliveryAt,
            e.LastSuccessAt,
            e.CreatedAt,
            e.UpdatedAt
        );
}
