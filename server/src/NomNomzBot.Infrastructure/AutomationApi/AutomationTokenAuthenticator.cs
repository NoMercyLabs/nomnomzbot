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
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// Resolves a presented data-plane secret to its <see cref="AutomationPrincipal"/> (automation-api.md §3):
/// SHA-256 hash lookup (cross-tenant by design — the secret IS the tenant selector, so the lookup ignores
/// the tenant filter), then fail-closed checks for revocation and expiry. <c>LastUsedAt</c> is stamped at
/// most once a minute so a chatty integration doesn't turn every call into a row write.
/// </summary>
public class AutomationTokenAuthenticator : IAutomationTokenAuthenticator
{
    private static readonly TimeSpan LastUsedWriteInterval = TimeSpan.FromMinutes(1);

    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public AutomationTokenAuthenticator(IApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<Result<AutomationPrincipal>> AuthenticateAsync(
        string presentedSecret,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(presentedSecret))
            return Unauthorized();

        string hash = AutomationApiTokenService.HashSecret(presentedSecret);
        // IgnoreQueryFilters: authentication happens BEFORE any tenant is known — the token row itself
        // names the tenant. Soft-deleted rows are excluded explicitly, keeping the delete tombstone dead.
        AutomationApiToken? token = await _db
            .AutomationApiTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.DeletedAt == null, ct);
        if (token is null)
            return Unauthorized();

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        if (token.RevokedAt is not null)
            return Unauthorized();
        if (token.ExpiresAt is { } expiry && expiry <= now)
            return Unauthorized();

        if (token.LastUsedAt is null || now - token.LastUsedAt >= LastUsedWriteInterval)
        {
            token.LastUsedAt = now;
            await _db.SaveChangesAsync(ct);
        }

        return Result.Success(
            new AutomationPrincipal(
                token.BroadcasterId,
                token.Id,
                token.Name,
                JsonSerializer.Deserialize<List<string>>(token.ScopesJson) ?? [],
                token.GetAllowedTargets()
            )
            {
                Credential = new(hash),
                AllowedSteps = token.GetAllowedSteps(),
            }
        );
    }

    public async Task<bool> IsStillValidAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (principal.Credential is not { } credential)
            return false;

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        AutomationApiToken? token = await _db
            .AutomationApiTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t =>
                    t.Id == principal.TokenId
                    && t.TokenHash == credential.Hash
                    && t.DeletedAt == null
                    && t.RevokedAt == null
                    && (t.ExpiresAt == null || t.ExpiresAt > now),
                ct
            );
        return token is not null && HasSameSteps(token.GetAllowedSteps(), principal.AllowedSteps);
    }

    // An open stream keeps the steps it signed in with, so a changed list ends it and the device signs in again.
    private static bool HasSameSteps(IReadOnlyList<string>? stored, IReadOnlyList<string>? held) =>
        (stored, held) switch
        {
            (null, null) => true,
            ({ } now, { } then) => now.SequenceEqual(then, StringComparer.Ordinal),
            _ => false,
        };

    /// <summary>One uniform rejection — why a credential failed is never disclosed to the caller.</summary>
    private static Result<AutomationPrincipal> Unauthorized() =>
        Result.Failure<AutomationPrincipal>("Invalid automation token.", "UNAUTHENTICATED");
}
