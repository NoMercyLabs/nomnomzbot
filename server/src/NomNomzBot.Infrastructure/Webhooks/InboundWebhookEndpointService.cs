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
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Webhooks;

/// <summary>
/// Inbound webhook endpoint CRUD (webhooks.md §3.1). Mints a 64-char opaque URL token and seals the per-provider
/// verification secret through the canonical <see cref="ITokenProtector"/> (per-tenant DEK, AAD bound to the
/// endpoint id so envelopes cannot be transplanted between endpoints). The plaintext secret is never persisted or
/// returned.
/// </summary>
public sealed class InboundWebhookEndpointService(
    IApplicationDbContext db,
    ITokenProtector tokenProtector,
    ISubjectKeyService subjectKeys,
    IConfiguration configuration,
    TimeProvider clock,
    IEventBus eventBus
) : IInboundWebhookEndpointService
{
    private const string Provider = "webhook:in";

    public async Task<Result<PagedList<InboundWebhookEndpointDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<InboundWebhookEndpoint> query = db.InboundWebhookEndpoints.Where(e =>
            e.BroadcasterId == broadcasterId && e.DeletedAt == null
        );
        int total = await query.CountAsync(ct);
        List<InboundWebhookEndpoint> rows = await query
            .OrderByDescending(e => e.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<InboundWebhookEndpointDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<InboundWebhookEndpointDto>> GetAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        InboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        return (endpoint is null) switch
        {
            true => Result.Failure<InboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND"),
            false => Result.Success(ToDto(endpoint)),
        };
    }

    public async Task<Result<InboundWebhookEndpointDto>> CreateAsync(
        Guid broadcasterId,
        Guid actorUserId,
        CreateInboundWebhookRequest request,
        CancellationToken ct = default
    )
    {
        if (request is { Adapter: WebhookAdapterKind.Generic, GenericConfig: null })
            return Result.Failure<InboundWebhookEndpointDto>(
                "A generic adapter requires a generic config.",
                "VALIDATION_FAILED"
            );
        if (
            request is { Adapter: WebhookAdapterKind.Generic, GenericConfig: { } config }
            && !config.HasCompleteVerificationMode()
        )
            return NoWayToCheckTheSecret();

        Result pipelineOk = await db.EnsurePipelineInChannelAsync(
            broadcasterId,
            request.TargetPipelineId,
            ct
        );
        if (pipelineOk.IsFailure)
            return pipelineOk.ToTyped<InboundWebhookEndpointDto>();

        Result targetOk = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<InboundWebhookEndpointDto>();

        DateTime now = clock.GetUtcNow().UtcDateTime;
        InboundWebhookEndpoint endpoint = new()
        {
            BroadcasterId = broadcasterId,
            Name = request.Name,
            Token = MintToken(),
            AdapterKind = request.Adapter,
            TargetPipelineId = request.TargetPipelineId,
            TargetEventType = request.TargetEventType,
            GenericConfigJson = (request.GenericConfig is null) switch
            {
                true => null,
                false => JsonConvert.SerializeObject(request.GenericConfig),
            },
            IsEnabled = request.IsEnabled,
            ReceiveCount = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };
        BindingTargetBinder.ApplyTo(endpoint, request.Target, endpoint.TargetPipelineId);
        await SealSecretAsync(endpoint, request.VerificationSecret, broadcasterId, ct);
        db.InboundWebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "created", ct);
        return Result.Success(ToDto(endpoint));
    }

    public async Task<Result<InboundWebhookEndpointDto>> UpdateAsync(
        Guid broadcasterId,
        Guid endpointId,
        UpdateInboundWebhookRequest request,
        CancellationToken ct = default
    )
    {
        InboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<InboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND");
        // Checked before any field changes; a call that leaves the config out keeps the saved one.
        if (
            endpoint.AdapterKind == WebhookAdapterKind.Generic
            && request.GenericConfig is { } replacement
            && !replacement.HasCompleteVerificationMode()
        )
            return NoWayToCheckTheSecret();

        if (request.Name is not null)
            endpoint.Name = request.Name;
        if (request.TargetPipelineId is not null)
        {
            Result pipelineOk = await db.EnsurePipelineInChannelAsync(
                broadcasterId,
                request.TargetPipelineId,
                ct
            );
            if (pipelineOk.IsFailure)
                return pipelineOk.ToTyped<InboundWebhookEndpointDto>();
            // An older client names only the pipeline: it replaces whatever target the endpoint held.
            if (request.Target is null)
                endpoint.SetBindingTarget(
                    new(BindingTargetKind.Pipeline, request.TargetPipelineId.ToString())
                );
        }
        Result targetOk = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<InboundWebhookEndpointDto>();
        BindingTargetBinder.ApplyTo(endpoint, request.Target, endpoint.TargetPipelineId);
        if (request.TargetEventType is not null)
            endpoint.TargetEventType = request.TargetEventType;
        if (request.GenericConfig is not null)
            endpoint.GenericConfigJson = JsonConvert.SerializeObject(request.GenericConfig);
        if (request.IsEnabled is { } enabled)
            endpoint.IsEnabled = enabled;
        if (!string.IsNullOrEmpty(request.VerificationSecret))
            await SealSecretAsync(endpoint, request.VerificationSecret, broadcasterId, ct);

        endpoint.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "updated", ct);
        return Result.Success(ToDto(endpoint));
    }

    public async Task<Result<InboundWebhookEndpointDto>> RotateTokenAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        InboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure<InboundWebhookEndpointDto>("Endpoint not found.", "NOT_FOUND");

        endpoint.Token = MintToken();
        endpoint.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "updated", ct);
        return Result.Success(ToDto(endpoint));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        InboundWebhookEndpoint? endpoint = await FindAsync(broadcasterId, endpointId, ct);
        if (endpoint is null)
            return Result.Failure("Endpoint not found.", "NOT_FOUND");
        endpoint.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, endpoint.Id, "deleted", ct);
        return Result.Success();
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

    private Task<InboundWebhookEndpoint?> FindAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct
    ) =>
        db.InboundWebhookEndpoints.FirstOrDefaultAsync(
            e => e.Id == endpointId && e.BroadcasterId == broadcasterId && e.DeletedAt == null,
            ct
        );

    private async Task SealSecretAsync(
        InboundWebhookEndpoint endpoint,
        string secret,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        endpoint.VerificationSecretEnvelope = await tokenProtector.ProtectAsync(
            secret,
            new(broadcasterId.ToString(), Provider, endpoint.Id.ToString()),
            ct
        );
        endpoint.EncryptionKeyId = await ResolveKeyIdAsync(broadcasterId, ct);
    }

    /// <summary>The DEK id <see cref="ITokenProtector"/> resolves for this tenant's inbound secrets (matches its derivation).</summary>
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

    private static Result<InboundWebhookEndpointDto> NoWayToCheckTheSecret() =>
        Result.Failure<InboundWebhookEndpointDto>(
            "Every call would be refused. Name the secret field in the body, or name the signature header "
                + "and the timestamp header.",
            "VALIDATION_FAILED"
        );

    private static string MintToken() =>
        Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)); // 64 url-safe chars

    private InboundWebhookEndpointDto ToDto(InboundWebhookEndpoint e) =>
        new(
            e.Id,
            e.Name,
            e.AdapterKind,
            $"{configuration["App:BaseUrl"]}/api/v1/webhooks/in/{e.Token}",
            !string.IsNullOrEmpty(e.VerificationSecretEnvelope),
            e.TargetPipelineId,
            e.TargetEventType,
            e.IsEnabled,
            e.LastReceivedAt,
            e.ReceiveCount,
            e.CreatedAt,
            e.UpdatedAt,
            // Non-secret custom-adapter signing config (header names, JSON paths) — surfaced so the dashboard can
            // pre-fill the inbound edit form. The verification secret is never part of this and stays sealed.
            string.IsNullOrEmpty(e.GenericConfigJson) switch
            {
                true => null,
                false => JsonConvert.DeserializeObject<GenericInboundConfig>(e.GenericConfigJson),
            }
        )
        {
            Target = e.GetBindingTarget(),
        };

    /// <summary>
    /// Counts what stops receiving when this ingest URL is retired. Both dependents carry a real
    /// <c>InboundWebhookEndpointId</c> FK, so the total is exhaustive.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    )
    {
        bool exists = await db.InboundWebhookEndpoints.AnyAsync(
            endpoint => endpoint.BroadcasterId == broadcasterId && endpoint.Id == endpointId,
            ct
        );
        if (!exists)
            return Result<BlastRadiusDto>.Failure(
                $"Inbound webhook endpoint '{endpointId}' was not found.",
                "NOT_FOUND"
            );

        List<string> sourceNames = await db
            .CustomDataSources.Where(source =>
                source.BroadcasterId == broadcasterId
                && source.InboundWebhookEndpointId == endpointId
            )
            .OrderBy(source => source.DisplayName)
            .Select(source => source.DisplayName)
            .ToListAsync(ct);

        int supporterFeeds = await db.SupporterConnections.CountAsync(
            connection =>
                connection.BroadcasterId == broadcasterId
                && connection.InboundWebhookEndpointId == endpointId,
            ct
        );

        List<BlastRadiusCategoryDto> categories = [];
        if (sourceNames.Count > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.CustomDataSources,
                    sourceNames.Count,
                    [.. sourceNames.Take(5)]
                )
            );
        if (supporterFeeds > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.SupporterConnections,
                    supporterFeeds,
                    []
                )
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: false));
    }
}
