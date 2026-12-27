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

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The crypto-shred-ready OAuth token vault (identity-auth §3.4). Owns <c>IntegrationConnection</c> +
/// <c>IntegrationToken</c>. Secrets are sealed by the canonical <see cref="ITokenProtector"/>
/// (per-subject DEK + AES-256-GCM AEAD over <see cref="ISubjectKeyService"/>) — this vault hand-rolls no
/// crypto; it only stores the sealed envelope and references the DEK that opens it. The plaintext token is
/// never persisted; reading it fails closed once the subject DEK is crypto-shredded.
/// </summary>
public sealed class IntegrationTokenVault : IIntegrationTokenVault
{
    private const int NeedsReauthThreshold = 3;
    private const string PlatformSubject = "_platform";

    // Connections this process already tried to decrypt while marked decrypt_failed. Process-wide because the
    // vault is scoped but the keys only change across a restart.
    private static readonly ConcurrentDictionary<Guid, byte> RetriedUndecryptable = new();

    private readonly IApplicationDbContext _db;
    private readonly ITokenProtector _tokenProtector;
    private readonly ISubjectKeyService _subjectKeys;
    private readonly IScopeGrantService _scopeGrant;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IntegrationTokenVault> _logger;
    private readonly IIntegrationTokenReadAudit? _readAudit;

    public IntegrationTokenVault(
        IApplicationDbContext db,
        ITokenProtector tokenProtector,
        ISubjectKeyService subjectKeys,
        IScopeGrantService scopeGrant,
        IEventBus eventBus,
        TimeProvider timeProvider,
        ILogger<IntegrationTokenVault> logger,
        IIntegrationTokenReadAudit? readAudit = null
    )
    {
        _readAudit = readAudit;
        _db = db;
        _tokenProtector = tokenProtector;
        _subjectKeys = subjectKeys;
        _scopeGrant = scopeGrant;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// A person's own sign-in: no channel, so many such rows share <c>(null, provider)</c> and only the
    /// account id tells them apart. A platform bot has its own provider key and keeps one row.
    /// </summary>
    private static bool IsPersonalConnection(UpsertConnectionDto request) =>
        request.BroadcasterId is null
        && request.Provider
            is AuthEnums.LoginProvider.Twitch
                or AuthEnums.LoginProvider.Kick
                or AuthEnums.LoginProvider.YouTube
                or AuthEnums.LoginProvider.Twitter;

    public async Task<Result<IntegrationConnectionDto>> UpsertConnectionAsync(
        UpsertConnectionDto request,
        CancellationToken cancellationToken = default
    )
    {
        // Match the LIVE connection by (BroadcasterId, Provider) only — NOT ProviderAccountId. Matching on the
        // account id let a reconnect (fresh identity fetch, a switch from the app-level client to a BYOC
        // client, or simply a re-fetch that resolved a different/nullable account id than the stale row's)
        // miss the existing row and INSERT a sibling instead of updating it, leaving the dashboard reading
        // whichever row insertion order happened to surface first (the qtkitte incident). IgnoreQueryFilters +
        // an explicit DeletedAt == null re-applies the tenant/soft-delete filtering by hand (identical to
        // MembershipService.FindAsync) so a soft-deleted prior connection never blocks — and never gets
        // silently revived by — a fresh connect; the filtered unique index on (BroadcasterId, Provider) WHERE
        // DeletedAt IS NULL is the DB-enforced half of this invariant.
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == request.BroadcasterId
                    && c.Provider == request.Provider
                    && c.DeletedAt == null
                    && (
                        !IsPersonalConnection(request)
                        || c.ProviderAccountId == request.ProviderAccountId
                    ),
                cancellationToken
            );

        bool isFirstConnect = connection is null;
        if (connection is null)
        {
            connection = new()
            {
                BroadcasterId = request.BroadcasterId,
                Provider = request.Provider,
                ProviderAccountId = request.ProviderAccountId,
                ProviderAccountName = request.ProviderAccountName,
                Status = AuthEnums.IntegrationStatus.Pending,
                Scopes = [.. request.Scopes],
                ClientId = request.ClientId,
                IsByok = request.IsByok,
                Settings = request.SettingsJson,
                ConnectedByUserId = request.ConnectedByUserId,
            };
            _db.IntegrationConnections.Add(connection);
        }
        else
        {
            connection.ProviderAccountId =
                request.ProviderAccountId ?? connection.ProviderAccountId;
            connection.ProviderAccountName = request.ProviderAccountName;
            connection.Scopes = [.. request.Scopes];
            connection.ClientId = request.ClientId;
            connection.IsByok = request.IsByok;
            connection.Settings = request.SettingsJson;
            connection.ConnectedByUserId = request.ConnectedByUserId;
            // Connecting again starts a new time; StoreTokensAsync fills it, and a token refresh keeps it.
            connection.ConnectedAt = null;
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (isFirstConnect)
            await _eventBus.PublishAsync(
                new IntegrationConnectedEvent
                {
                    BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                    ConnectionId = connection.Id,
                    Provider = connection.Provider,
                    ProviderAccountId = connection.ProviderAccountId ?? string.Empty,
                },
                cancellationToken
            );

        return Result.Success(ToDto(connection));
    }

    public async Task<Result> StoreTokensAsync(
        Guid connectionId,
        StoreTokensDto tokens,
        IReadOnlyList<string>? grantedScopes = null,
        CancellationToken cancellationToken = default
    )
    {
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null)
            return Result.Failure("No such connection.", "NOT_FOUND");

        string subject = SubjectId(connection.BroadcasterId);
        Guid encryptionKeyId = await ResolveKeyIdAsync(
            connection.Provider,
            subject,
            cancellationToken
        );

        await UpsertTokenAsync(
            connection,
            AuthEnums.TokenType.Access,
            tokens.AccessToken,
            tokens.AccessExpiresAt,
            encryptionKeyId,
            cancellationToken
        );
        if (tokens.RefreshToken is not null)
            await UpsertTokenAsync(
                connection,
                AuthEnums.TokenType.Refresh,
                tokens.RefreshToken,
                null,
                encryptionKeyId,
                cancellationToken
            );
        if (tokens.AppToken is not null)
            await UpsertTokenAsync(
                connection,
                AuthEnums.TokenType.App,
                tokens.AppToken,
                null,
                encryptionKeyId,
                cancellationToken
            );

        connection.Status = AuthEnums.IntegrationStatus.Connected;
        connection.ConsecutiveFailureCount = 0;
        connection.LastErrorAt = null;
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        connection.ConnectedAt ??= now;
        connection.LastRefreshedAt = now;

        await _db.SaveChangesAsync(cancellationToken);

        // Keep the stored grant set truthful (identity-auth §3.4a) on every store/refresh. The reconcile
        // Result was previously awaited and discarded here, so a reconcile failure (S070) was invisible to
        // every caller — StoreTokensAsync always reported success regardless. Surface it instead.
        if (grantedScopes is not null)
        {
            Result<IReadOnlyList<string>> reconcile = await _scopeGrant.ReconcileGrantedScopesAsync(
                connectionId,
                grantedScopes,
                cancellationToken
            );
            if (reconcile.IsFailure)
            {
                _logger.LogError(
                    "Scope reconcile failed for connection {ConnectionId}: {Error} ({ErrorCode})",
                    connectionId,
                    reconcile.ErrorMessage,
                    reconcile.ErrorCode
                );
                return Result.Failure(reconcile.ErrorMessage, reconcile.ErrorCode);
            }
        }

        await _eventBus.PublishAsync(
            new IntegrationTokenRefreshedEvent
            {
                BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                ConnectionId = connection.Id,
                Provider = connection.Provider,
                ExpiresAt = tokens.AccessExpiresAt ?? now,
            },
            cancellationToken
        );

        return Result.Success();
    }

    public async Task<Result<DecryptedTokenDto>> GetAccessTokenAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default
    ) => await GetTokenAsync(connectionId, AuthEnums.TokenType.Access, cancellationToken);

    public async Task<Result<DecryptedTokenDto>> GetRefreshTokenAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default
    ) => await GetTokenAsync(connectionId, AuthEnums.TokenType.Refresh, cancellationToken);

    public Task<Result> MarkRefreshFailureAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    ) => RecordRefreshFailureAsync(connectionId, error, refusedForGood: false, cancellationToken);

    public Task<Result> MarkRefreshRefusedAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    ) => RecordRefreshFailureAsync(connectionId, error, refusedForGood: true, cancellationToken);

    private async Task<Result> RecordRefreshFailureAsync(
        Guid connectionId,
        string error,
        bool refusedForGood,
        CancellationToken cancellationToken
    )
    {
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null)
            return Result.Failure("No such connection.", "NOT_FOUND");

        // A disconnected service has no token to refresh; a late refresh must not ask for a new sign-in.
        if (connection.Status == AuthEnums.IntegrationStatus.Revoked)
            return Result.Success();

        // A refusal on a connection already waiting for the owner changes nothing: a fresh LastErrorAt
        // would mint a new inbox key and bring back a prompt the owner dismissed.
        if (refusedForGood && connection.Status == AuthEnums.IntegrationStatus.NeedsReauth)
            return Result.Success();

        connection.ConsecutiveFailureCount++;
        connection.LastErrorAt = _timeProvider.GetUtcNow().UtcDateTime;

        bool crossedThreshold =
            refusedForGood || connection.ConsecutiveFailureCount >= NeedsReauthThreshold;
        if (crossedThreshold)
            connection.Status = AuthEnums.IntegrationStatus.NeedsReauth;

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning(
            "Integration {ConnectionId} refresh failure #{Count}: {Error}",
            connectionId,
            connection.ConsecutiveFailureCount,
            error
        );
        await PublishIntegrationErrorAsync(connection, error, cancellationToken);

        if (crossedThreshold)
            await _eventBus.PublishAsync(
                new IntegrationNeedsReauthEvent
                {
                    BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                    ConnectionId = connection.Id,
                    Provider = connection.Provider,
                    ConsecutiveFailureCount = connection.ConsecutiveFailureCount,
                },
                cancellationToken
            );

        return Result.Success();
    }

    public async Task<Result> MarkTransientRefreshFailureAsync(
        Guid connectionId,
        string error,
        CancellationToken cancellationToken = default
    )
    {
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null)
            return Result.Failure("No such connection.", "NOT_FOUND");

        connection.LastErrorAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning(
            "Integration {ConnectionId} refresh failed transiently, backing off: {Error}",
            connectionId,
            error
        );
        await PublishIntegrationErrorAsync(connection, error, cancellationToken);
        return Result.Success();
    }

    private const string SafeRefreshFailureSummary = "Token refresh failed.";

    // Every current caller passes a fixed status text, but the event reaches scripts and the dashboard, so a
    // free-form string (a response body, a URL, a token) is never passed on: only short plain text goes through.
    private static readonly Regex SafeErrorText = new(
        @"^[A-Za-z0-9 _().:,-]{1,120}$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50)
    );

    private static readonly Regex TokenLikeRun = new(
        @"[A-Za-z0-9_.-]{32,}",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50)
    );

    private static string ToSafeErrorText(string error) =>
        (SafeErrorText.IsMatch(error) && !TokenLikeRun.IsMatch(error)) switch
        {
            true => error,
            false => SafeRefreshFailureSummary,
        };

    private Task PublishIntegrationErrorAsync(
        IntegrationConnection connection,
        string error,
        CancellationToken cancellationToken
    ) =>
        _eventBus.PublishAsync(
            new IntegrationErrorEvent
            {
                BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                IntegrationName = connection.Provider,
                ErrorMessage = ToSafeErrorText(error),
            },
            cancellationToken
        );

    public async Task<Result> RevokeConnectionAsync(
        Guid connectionId,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null)
            return Result.Success(); // idempotent

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        List<IntegrationToken> tokens = await _db
            .IntegrationTokens.IgnoreQueryFilters()
            .Where(t => t.ConnectionId == connectionId)
            .ToListAsync(cancellationToken);
        foreach (IntegrationToken token in tokens)
        {
            // Also a token that was deleted before: no cipher outlives the connection.
            token.ShredSecrets();
            token.DeletedAt ??= now;
        }

        connection.Status = AuthEnums.IntegrationStatus.Revoked;
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new IntegrationDisconnectedEvent
            {
                BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                ConnectionId = connection.Id,
                Provider = connection.Provider,
                Reason = reason,
            },
            cancellationToken
        );

        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<IntegrationConnectionDto>>> ListConnectionsAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<IntegrationConnection> connections = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c => c.DeletedAt == null && c.BroadcasterId == broadcasterId)
            .ToListAsync(cancellationToken);

        IReadOnlyList<IntegrationConnectionDto> dtos = [.. connections.Select(ToDto)];
        return Result.Success(dtos);
    }

    // ─── Helpers ───────────────────────────────────────────────────────────────

    private async Task<Result<DecryptedTokenDto>> GetTokenAsync(
        Guid connectionId,
        string tokenType,
        CancellationToken cancellationToken
    )
    {
        // AsNoTracking on both reads: a refresh path re-checks this same read AFTER acquiring the S036
        // per-connection refresh gate, on the SAME scoped DbContext it used before waiting — without
        // no-tracking, EF's identity map would hand back the pre-wait tracked instance instead of the row a
        // concurrent winner just rewrote, defeating the "only one provider call" guarantee that gate exists
        // to give.
        IntegrationConnection? connection = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null)
            return Result.Failure<DecryptedTokenDto>("No such connection.", "NOT_FOUND");

        // The keys are fixed for the life of the process, so a marked connection is retried once per process:
        // a mark left by a key that was missing or wrong clears on the restart that restores the key.
        bool marked = connection.Status == AuthEnums.IntegrationStatus.DecryptFailed;
        if (marked && !RetriedUndecryptable.TryAdd(connectionId, 0))
            return UndecryptableFailure();

        IntegrationToken? token = await _db
            .IntegrationTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t =>
                    t.ConnectionId == connectionId
                    && t.TokenType == tokenType
                    && t.DeletedAt == null,
                cancellationToken
            );
        if (token is null)
            return Result.Failure<DecryptedTokenDto>("No such token.", "NOT_FOUND");

        string? plaintext = await _tokenProtector.TryUnprotectAsync(
            token.CipherText,
            new(SubjectId(connection.BroadcasterId), connection.Provider, tokenType),
            cancellationToken
        );
        if (plaintext is null)
        {
            // Null means the DEK was crypto-shredded, the AAD/tag failed, or the value is malformed —
            // fail closed (the GDPR guarantee surfaced to callers). No retry can ever open this token, so
            // the connection is marked decrypt_failed: later reads stop here without decrypting again.
            RetriedUndecryptable.TryAdd(connectionId, 0);
            await MarkUndecryptableAsync(connection, cancellationToken);
            return UndecryptableFailure();
        }

        if (marked)
            await ClearUndecryptableAsync(connection, cancellationToken);

        if (_readAudit is not null)
            await _readAudit.RecordAsync(
                connection.Id,
                connection.BroadcasterId,
                connection.Provider,
                tokenType,
                cancellationToken
            );

        bool isExpired = token.ExpiresAt is { } exp && exp <= _timeProvider.GetUtcNow().UtcDateTime;
        return Result.Success(
            new DecryptedTokenDto(plaintext, tokenType, token.ExpiresAt, isExpired)
        );
    }

    private static Result<DecryptedTokenDto> UndecryptableFailure() =>
        Result.Failure<DecryptedTokenDto>("The token could not be decrypted.", "DECRYPT_FAILED");

    /// <summary>
    /// Flips a connection whose stored token cannot be decrypted to <c>decrypt_failed</c>, once. A set-based
    /// update, not a tracked save: this runs inside a READ that may share its DbContext with a caller's
    /// unit of work, and a SaveChanges here would flush that caller's pending changes. The failure counter is
    /// left alone — nothing failed to refresh, the token is simply unusable. The tokens stay in place; only a
    /// fresh grant (<see cref="StoreTokensAsync"/>) replaces them and clears the status.
    /// </summary>
    private async Task MarkUndecryptableAsync(
        IntegrationConnection connection,
        CancellationToken cancellationToken
    )
    {
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        int marked = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Id == connection.Id && c.Status != AuthEnums.IntegrationStatus.DecryptFailed
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(c => c.Status, AuthEnums.IntegrationStatus.DecryptFailed)
                        .SetProperty(c => c.LastErrorAt, now),
                cancellationToken
            );
        if (marked == 0)
            return;

        SyncTrackedCopy(connection.Id, AuthEnums.IntegrationStatus.DecryptFailed, now);

        _logger.LogWarning(
            "Integration {ConnectionId} ({Provider}) holds a token that cannot be decrypted; marked decrypt_failed",
            connection.Id,
            connection.Provider
        );
        await _eventBus.PublishAsync(
            new IntegrationNeedsReauthEvent
            {
                BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                ConnectionId = connection.Id,
                Provider = connection.Provider,
                ConsecutiveFailureCount = connection.ConsecutiveFailureCount,
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Returns a <c>decrypt_failed</c> connection whose token opened again to <c>connected</c>, set-based for the
    /// same reason the mark is, and announces it so the attention inbox drops the reconnect item.
    /// </summary>
    private async Task ClearUndecryptableAsync(
        IntegrationConnection connection,
        CancellationToken cancellationToken
    )
    {
        int cleared = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Id == connection.Id && c.Status == AuthEnums.IntegrationStatus.DecryptFailed
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(c => c.Status, AuthEnums.IntegrationStatus.Connected)
                        .SetProperty(c => c.LastErrorAt, (DateTime?)null),
                cancellationToken
            );
        if (cleared == 0)
            return;

        SyncTrackedCopy(connection.Id, AuthEnums.IntegrationStatus.Connected, null);

        _logger.LogInformation(
            "Integration {ConnectionId} ({Provider}) decrypts again; cleared decrypt_failed",
            connection.Id,
            connection.Provider
        );
        await _eventBus.PublishAsync(
            new IntegrationConnectedEvent
            {
                BroadcasterId = connection.BroadcasterId ?? Guid.Empty,
                ConnectionId = connection.Id,
                Provider = connection.Provider,
                ProviderAccountId = connection.ProviderAccountId ?? string.Empty,
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Brings a copy of the row the caller's context already tracks in line with the set-based update, so a
    /// later tracked write in the same unit of work (a fresh grant setting it back to connected) is seen as a
    /// change and saved, instead of being compared against the stale pre-update value and skipped.
    /// </summary>
    private void SyncTrackedCopy(Guid connectionId, string status, DateTime? lastErrorAt)
    {
        IntegrationConnection? tracked = _db.IntegrationConnections.Local.FirstOrDefault(c =>
            c.Id == connectionId
        );
        if (tracked is null)
            return;

        EntityEntry entry = _db.Entry(tracked);
        entry.Property(nameof(IntegrationConnection.Status)).OriginalValue = status;
        entry.Property(nameof(IntegrationConnection.LastErrorAt)).OriginalValue = lastErrorAt;
        tracked.Status = status;
        tracked.LastErrorAt = lastErrorAt;
    }

    private async Task UpsertTokenAsync(
        IntegrationConnection connection,
        string tokenType,
        string plaintext,
        DateTime? expiresAt,
        Guid encryptionKeyId,
        CancellationToken cancellationToken
    )
    {
        string sealedEnvelope = await _tokenProtector.ProtectAsync(
            plaintext,
            new(SubjectId(connection.BroadcasterId), connection.Provider, tokenType),
            cancellationToken
        );

        IntegrationToken? token = await _db
            .IntegrationTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                t => t.ConnectionId == connection.Id && t.TokenType == tokenType,
                cancellationToken
            );

        if (token is null)
        {
            token = new()
            {
                ConnectionId = connection.Id,
                BroadcasterId = connection.BroadcasterId,
                TokenType = tokenType,
                EncryptionKeyId = encryptionKeyId,
            };
            _db.IntegrationTokens.Add(token);
        }

        token.CipherText = sealedEnvelope;
        token.BroadcasterId = connection.BroadcasterId;
        token.EncryptionKeyId = encryptionKeyId;
        token.ExpiresAt = expiresAt;
        token.RotatedAt = _timeProvider.GetUtcNow().UtcDateTime;
        token.DeletedAt = null;
    }

    /// <summary>
    /// The crypto subject for a connection's tokens: the tenant Guid as a string, or the platform sentinel
    /// for global connections (the shared bot). Matches <see cref="ITokenProtector"/>'s AAD subject and
    /// <c>TwitchAuthService.SubjectId</c> so the same envelope re-opens across services.
    /// </summary>
    private static string SubjectId(Guid? broadcasterId) =>
        broadcasterId?.ToString() ?? PlatformSubject;

    /// <summary>
    /// Resolves the DEK id that <see cref="ITokenProtector"/> will use for this subject+provider, so it can
    /// be recorded on <c>IntegrationToken.EncryptionKeyId</c>. Reproduces the protector's deterministic
    /// subject identity (SHA-256 of <c>provider:subject</c>) so both resolve the same key.
    /// </summary>
    private async Task<Guid> ResolveKeyIdAsync(
        string provider,
        string subject,
        CancellationToken cancellationToken
    )
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{provider}:{subject}"));
        Guid subjectUserId = new(hash.AsSpan(0, 16));
        string subjectIdHash = Convert.ToHexStringLower(hash);

        Result<Guid> keyId = await _subjectKeys.GetOrCreateSubjectKeyAsync(
            subjectUserId,
            subjectIdHash,
            cancellationToken
        );
        return keyId.IsSuccess ? keyId.Value : Guid.Empty;
    }

    private static IntegrationConnectionDto ToDto(IntegrationConnection c) =>
        new(
            c.Id,
            c.BroadcasterId,
            c.Provider,
            c.ProviderAccountId,
            c.ProviderAccountName,
            c.Status,
            [.. c.Scopes],
            c.IsByok,
            c.ConnectedAt,
            c.LastRefreshedAt,
            c.ConsecutiveFailureCount
        );
}
