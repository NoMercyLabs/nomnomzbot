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
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Automation.Events;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// Automation token management (automation-api.md §3). The secret is minted from 32 CSPRNG bytes with
/// the <c>nnzb_ak_</c> prefix, returned exactly once, and persisted only as its SHA-256 hex — the same
/// discipline the refresh-token store uses. Every issue/rotate/revoke publishes a credential-audit
/// event (journaled, never streamed). Revocation tombstones the row; rotation refuses a revoked or
/// expired credential rather than resurrecting it.
/// </summary>
public class AutomationApiTokenService : IAutomationApiTokenService
{
    private const string SecretPrefix = "nnzb_ak_";
    private static readonly string[] KnownScopes = ["invoke", "read", "events", "chat"];
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(365);
    private static readonly TimeSpan MaxLifetime = TimeSpan.FromDays(730);

    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;
    private readonly IAutomationEventRegistry _eventRegistry;
    private readonly AutomationStepAccess _steps;

    public AutomationApiTokenService(
        IApplicationDbContext db,
        IEventBus eventBus,
        TimeProvider clock,
        IAutomationEventRegistry eventRegistry,
        AutomationStepAccess steps
    )
    {
        _db = db;
        _eventBus = eventBus;
        _clock = clock;
        _eventRegistry = eventRegistry;
        _steps = steps;
    }

    public Task<Result<IReadOnlyList<AutomationEventCatalogItem>>> GetEventCatalogAsync(
        CancellationToken ct = default
    ) => Task.FromResult(Result.Success(_eventRegistry.Catalog));

    public async Task<Result<PagedList<AutomationTokenDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<AutomationApiToken> query = _db.AutomationApiTokens.Where(t =>
            t.BroadcasterId == broadcasterId
        );
        int total = await query.CountAsync(ct);
        List<AutomationApiToken> rows = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<AutomationTokenDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<IssuedAutomationTokenDto>> CreateAsync(
        Guid broadcasterId,
        Guid createdByUserId,
        CreateAutomationTokenRequest request,
        CancellationToken ct = default
    )
    {
        Result scopesValid = ValidateScopes(request.Scopes);
        if (scopesValid.IsFailure)
            return Result.Failure<IssuedAutomationTokenDto>(
                scopesValid.ErrorMessage!,
                scopesValid.ErrorCode!
            );

        // IgnoreQueryFilters: the DB unique index (BroadcasterId, Name) sees soft-deleted rows too —
        // an app-side check that missed one would surface as a 500 on insert instead of ALREADY_EXISTS.
        bool nameTaken = await _db
            .AutomationApiTokens.IgnoreQueryFilters()
            .AnyAsync(t => t.BroadcasterId == broadcasterId && t.Name == request.Name, ct);
        if (nameTaken)
            return Result.Failure<IssuedAutomationTokenDto>(
                $"A token named '{request.Name}' already exists.",
                "ALREADY_EXISTS"
            );

        Result<List<BindingTarget>> allowedTargets = await EffectiveAllowedTargetsAsync(
            broadcasterId,
            request,
            ct
        );
        if (allowedTargets.IsFailure)
            return Result.Failure<IssuedAutomationTokenDto>(
                allowedTargets.ErrorMessage!,
                allowedTargets.ErrorCode!
            );

        string? allowedStepsJson = null;
        if (request.AllowedSteps is { } picks)
        {
            Result<List<string>> picked = await _steps.PickAsync(
                broadcasterId,
                createdByUserId,
                picks,
                ct
            );
            if (picked.IsFailure)
                return picked.ToTyped<IssuedAutomationTokenDto>();
            allowedStepsJson = JsonSerializer.Serialize(picked.Value);
        }

        (string secret, string hash, string prefix) = MintSecret();
        AutomationApiToken token = new()
        {
            BroadcasterId = broadcasterId,
            Name = request.Name,
            TokenHash = hash,
            TokenPrefix = prefix,
            ScopesJson = JsonSerializer.Serialize(Normalize(request.Scopes)),
            AllowedTargetsJson = (allowedTargets.Value is { Count: > 0 }) switch
            {
                true => BindingTargetJson.SerializeList(allowedTargets.Value),
                false => null,
            },
            AllowedStepsJson = allowedStepsJson,
            ExpiresAt = ResolveExpiry(request.ExpiresAt),
            CreatedByUserId = createdByUserId,
        };
        _db.AutomationApiTokens.Add(token);
        await _db.SaveChangesAsync(ct);

        await PublishIssuedAsync(token, createdByUserId, wasRotation: false, ct);
        return Result.Success(new IssuedAutomationTokenDto(secret, ToDto(token)));
    }

    /// <summary>A missing expiry becomes the default lifetime; a given one is capped at the maximum.</summary>
    private DateTime ResolveExpiry(DateTime? requested)
    {
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        DateTime max = now.Add(MaxLifetime);
        return requested switch
        {
            null => now.Add(DefaultLifetime),
            DateTime given when given > max => max,
            DateTime given => given,
        };
    }

    public async Task<Result<IssuedAutomationTokenDto>> RotateAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        CancellationToken ct = default
    )
    {
        AutomationApiToken? token = await _db.AutomationApiTokens.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.Id == tokenId,
            ct
        );
        if (token is null)
            return Errors.NotFound<IssuedAutomationTokenDto>(
                "Automation token",
                tokenId.ToString()
            );
        if (token.RevokedAt is not null)
            return Errors
                .ValidationFailed("A revoked token cannot be rotated — create a new one.")
                .ToTyped<IssuedAutomationTokenDto>();
        if (token.ExpiresAt is { } expiry && expiry <= _clock.GetUtcNow().UtcDateTime)
            return Errors
                .ValidationFailed("An expired token cannot be rotated — create a new one.")
                .ToTyped<IssuedAutomationTokenDto>();
        Result steps = await CheckStepsForRotationAsync(token, actorUserId, ct);
        if (steps.IsFailure)
            return steps.ToTyped<IssuedAutomationTokenDto>();

        (string secret, string hash, string prefix) = MintSecret();
        token.TokenHash = hash;
        token.TokenPrefix = prefix;
        await _db.SaveChangesAsync(ct);

        await PublishIssuedAsync(token, actorUserId, wasRotation: true, ct);
        return Result.Success(new IssuedAutomationTokenDto(secret, ToDto(token)));
    }

    // The new secret goes to the person who rotates, so they must be allowed to do what the key can do.
    private async Task<Result> CheckStepsForRotationAsync(
        AutomationApiToken token,
        Guid actorUserId,
        CancellationToken ct
    )
    {
        if (token.GetAllowedSteps() is not { } steps || token.CreatedByUserId == actorUserId)
            return Result.Success();

        return await _steps.FirstRefusedAsync(token.BroadcasterId, actorUserId, steps, ct) switch
        {
            null => Result.Success(),
            { } step => Result.Failure(
                $"This key can run the step '{step}', and you may not run that step yourself. Ask its maker or the streamer for a new secret.",
                "FORBIDDEN"
            ),
        };
    }

    public async Task<Result<AutomationTokenDto>> SetStepsAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        IReadOnlyList<string> steps,
        CancellationToken ct = default
    )
    {
        AutomationApiToken? token = await _db.AutomationApiTokens.FirstOrDefaultAsync(
            row => row.BroadcasterId == broadcasterId && row.Id == tokenId,
            ct
        );
        if (token is null)
            return Errors.NotFound<AutomationTokenDto>("Automation token", tokenId.ToString());
        if (token.RevokedAt is not null)
            return Errors
                .ValidationFailed("The steps of a revoked token cannot change — create a new one.")
                .ToTyped<AutomationTokenDto>();

        IReadOnlyList<string> before = token.GetAllowedSteps() ?? [];
        List<string> kept =
        [
            .. before.Where(step => steps.Contains(step, StringComparer.OrdinalIgnoreCase)),
        ];
        Result<List<string>> added = await PickAddedAsync(
            token,
            actorUserId,
            [.. steps.Except(kept, StringComparer.OrdinalIgnoreCase)],
            ct
        );
        if (added.IsFailure)
            return added.ToTyped<AutomationTokenDto>();

        token.AllowedStepsJson = JsonSerializer.Serialize<List<string>>([.. kept, .. added.Value]);
        await _db.SaveChangesAsync(ct);
        return Result.Success(ToDto(token));
    }

    /// <summary>The new steps of a key, when the person who adds them and the maker of the key may both run them.</summary>
    private async Task<Result<List<string>>> PickAddedAsync(
        AutomationApiToken token,
        Guid actorUserId,
        IReadOnlyList<string> names,
        CancellationToken ct
    )
    {
        Result<List<string>> picked = await _steps.PickAsync(
            token.BroadcasterId,
            actorUserId,
            names,
            ct
        );
        if (picked.IsFailure || token.CreatedByUserId == actorUserId)
            return picked;

        return await _steps.FirstRefusedAsync(
            token.BroadcasterId,
            token.CreatedByUserId,
            picked.Value,
            ct
        ) switch
        {
            null => picked,
            { } step => Result.Failure<List<string>>(
                $"The person who made this key may not run the step '{step}', so the key could not run it. Make a new key for it.",
                "FORBIDDEN"
            ),
        };
    }

    private static readonly TimeSpan RefreshExtension = TimeSpan.FromDays(30);

    public async Task<Result<IssuedAutomationTokenDto>> RefreshSelfAsync(
        Guid broadcasterId,
        Guid tokenId,
        CancellationToken ct = default
    )
    {
        AutomationApiToken? token = await _db.AutomationApiTokens.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.Id == tokenId,
            ct
        );
        if (token is null)
            return Errors.NotFound<IssuedAutomationTokenDto>(
                "Automation token",
                tokenId.ToString()
            );
        if (token.RevokedAt is not null)
            return Result.Failure<IssuedAutomationTokenDto>(
                "This token has been revoked.",
                "TOKEN_REVOKED"
            );
        if (token.ExpiresAt is { } expiresAt && expiresAt <= _clock.GetUtcNow().UtcDateTime)
            return Result.Failure<IssuedAutomationTokenDto>(
                "This token has expired — pair the device again.",
                "TOKEN_EXPIRED"
            );

        (string secret, string hash, string prefix) = MintSecret();
        token.TokenHash = hash;
        token.TokenPrefix = prefix;
        token.ExpiresAt = _clock.GetUtcNow().UtcDateTime.Add(RefreshExtension);
        await _db.SaveChangesAsync(ct);

        await PublishIssuedAsync(token, token.CreatedByUserId, wasRotation: true, ct);
        return Result.Success(new IssuedAutomationTokenDto(secret, ToDto(token)));
    }

    public async Task<Result<bool>> RevokeAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        CancellationToken ct = default
    )
    {
        AutomationApiToken? token = await _db.AutomationApiTokens.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.Id == tokenId,
            ct
        );
        if (token is null)
            return Errors.NotFound<bool>("Automation token", tokenId.ToString());
        if (token.RevokedAt is not null)
            return Result.Success(true); // idempotent — the tombstone (and its audit event) already exist

        token.RevokedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        await _eventBus.PublishAsync(
            new AutomationTokenRevokedEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                TokenId = token.Id,
                RevokedByUserId = actorUserId,
            },
            ct
        );
        return Result.Success(true);
    }

    private async Task PublishIssuedAsync(
        AutomationApiToken token,
        Guid actorUserId,
        bool wasRotation,
        CancellationToken ct
    ) =>
        await _eventBus.PublishAsync(
            new AutomationTokenIssuedEvent
            {
                BroadcasterId = token.BroadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                TokenId = token.Id,
                TokenName = token.Name,
                Scopes = DeserializeScopes(token.ScopesJson),
                CreatedByUserId = actorUserId,
                WasRotation = wasRotation,
            },
            ct
        );

    private static Result ValidateScopes(IReadOnlyList<string> scopes)
    {
        if (scopes.Count == 0)
            return Errors.ValidationFailed("At least one scope is required.");
        foreach (string scope in scopes)
            if (!KnownScopes.Contains(scope))
                return Errors.ValidationFailed(
                    $"Unknown scope '{scope}' — valid scopes: {string.Join(", ", KnownScopes)}."
                );
        return Result.Success();
    }

    private static List<string> Normalize(IReadOnlyList<string> scopes) =>
        [.. scopes.Distinct().OrderBy(s => Array.IndexOf(KnownScopes, s))];

    /// <summary>32 CSPRNG bytes behind the <c>nnzb_ak_</c> marker; the prefix is the display handle.</summary>
    private static (string Secret, string Hash, string Prefix) MintSecret()
    {
        string secret = SecretPrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        string hash = HashSecret(secret);
        string prefix = secret[..(SecretPrefix.Length + 4)];
        return (secret, hash, prefix);
    }

    /// <summary>The stored (and lookup) form of a presented secret — SHA-256 lowercase hex.</summary>
    public static string HashSecret(string secret) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>The pinned set a create request asks for: its targets plus its pipeline ids as pipeline targets.</summary>
    private async Task<Result<List<BindingTarget>>> EffectiveAllowedTargetsAsync(
        Guid broadcasterId,
        CreateAutomationTokenRequest request,
        CancellationToken ct
    )
    {
        List<BindingTarget> targets = [];
        foreach (AutomationTargetDto dto in request.AllowedTargets ?? [])
        {
            Result<BindingTarget> parsed = dto.ToTarget();
            if (parsed.IsFailure)
                return Result.Failure<List<BindingTarget>>(parsed.ErrorMessage!, parsed.ErrorCode!);

            Result owned = await BindingTargetBinder.ValidateAsync(
                _db,
                broadcasterId,
                parsed.Value,
                ct
            );
            if (owned.IsFailure)
                return Result.Failure<List<BindingTarget>>(owned.ErrorMessage!, owned.ErrorCode!);

            targets.Add(parsed.Value);
        }

        foreach (Guid pipelineId in request.AllowedPipelineIds ?? [])
            targets.Add(new BindingTarget(BindingTargetKind.Pipeline, pipelineId.ToString()));

        return Result.Success(targets);
    }

    internal static IReadOnlyList<string> DeserializeScopes(string json) =>
        JsonSerializer.Deserialize<List<string>>(json) ?? [];

    private static AutomationTokenDto ToDto(AutomationApiToken t) =>
        new(
            t.Id,
            t.Name,
            t.TokenPrefix,
            DeserializeScopes(t.ScopesJson),
            [
                .. (t.GetAllowedTargets() ?? [])
                    .Where(a => a.Kind == BindingTargetKind.Pipeline)
                    .Select(a => Guid.Parse(a.Id!)),
            ],
            [.. (t.GetAllowedTargets() ?? []).Select(AutomationTargetDto.From)],
            t.LastUsedAt,
            t.ExpiresAt,
            t.RevokedAt,
            t.CreatedAt,
            t.GetAllowedSteps()
        );
}
