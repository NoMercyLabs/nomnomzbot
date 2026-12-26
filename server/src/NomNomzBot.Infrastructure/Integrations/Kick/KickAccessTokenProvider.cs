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

using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Integrations.Kick;

/// <summary>
/// <see cref="IKickAccessTokenProvider"/> over the vaulted connections <see cref="KickConnections"/> finds.
/// The channel's <c>ExternalChannelId</c> is the streamer's numeric Kick account id. An expiring token refreshes against
/// id.kick.com with the shared app credentials — Kick is OAuth 2.1 and ROTATES the refresh token on
/// every grant, so the NEW pair is re-vaulted (losing it would strand the connection); a failed refresh
/// is marked on the connection so the reauth surface fires.
/// </summary>
public sealed class KickAccessTokenProvider : IKickAccessTokenProvider
{
    private const string TokenEndpoint = "https://id.kick.com/oauth/token";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly IApplicationDbContext _db;
    private readonly IIntegrationTokenVault _vault;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly TimeProvider _clock;
    private readonly HttpClient _http;
    private readonly ILogger<KickAccessTokenProvider> _logger;
    private readonly Identity.IConnectionRefreshGate _refreshGate;
    private readonly Identity.IProviderTokenRejections _rejections;

    public KickAccessTokenProvider(
        IApplicationDbContext db,
        IIntegrationTokenVault vault,
        ISystemCredentialsProvider credentials,
        TimeProvider clock,
        IHttpClientFactory httpClientFactory,
        ILogger<KickAccessTokenProvider> logger,
        Identity.IConnectionRefreshGate refreshGate,
        Identity.IProviderTokenRejections rejections
    )
    {
        _rejections = rejections;
        _db = db;
        _vault = vault;
        _credentials = credentials;
        _clock = clock;
        _http = httpClientFactory.CreateClient("kick");
        _logger = logger;
        _refreshGate = refreshGate;
    }

    public Task<KickAccess?> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        ResolveAsync(
            broadcasterId,
            accountId =>
                KickConnections.StreamerAsync(_db, broadcasterId, accountId, cancellationToken),
            cancellationToken
        );

    public Task<KickAccess?> GetOwnBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        ResolveAsync(
            broadcasterId,
            _ => KickConnections.OwnBotAsync(_db, broadcasterId, cancellationToken),
            cancellationToken
        );

    private async Task<KickAccess?> ResolveAsync(
        Guid broadcasterId,
        Func<string, Task<IntegrationConnection?>> findConnectionAsync,
        CancellationToken cancellationToken
    )
    {
        string? externalId = await _db
            .Channels.Where(c => c.Id == broadcasterId && c.Provider == AuthEnums.Platform.Kick)
            .Select(c => c.ExternalChannelId)
            .FirstOrDefaultAsync(cancellationToken);
        if (
            externalId is null
            || !long.TryParse(
                externalId,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long kickUserId
            )
        )
        {
            _logger.LogDebug(
                "No Kick channel identity for broadcaster {BroadcasterId}",
                broadcasterId
            );
            return null;
        }

        IntegrationConnection? connection = await findConnectionAsync(externalId);
        if (connection is null)
        {
            _logger.LogDebug(
                "No such Kick connection for account {KickUserId} (broadcaster {BroadcasterId})",
                kickUserId,
                broadcasterId
            );
            return null;
        }

        string? token = await UsableTokenAsync(connection.Id, cancellationToken);
        return token switch
        {
            null => null,
            _ => new(token, kickUserId),
        };
    }

    /// <summary>The stored access token, refreshed first when it is about to expire.</summary>
    private async Task<string?> UsableTokenAsync(
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        Result<DecryptedTokenDto> access = await _vault.GetAccessTokenAsync(
            connectionId,
            cancellationToken
        );
        if (access.IsFailure)
            return null;
        _rejections.Remember(access.Value.Value, connectionId);

        bool expiring =
            access.Value.IsExpired
            || (
                access.Value.ExpiresAt is { } expiresAt
                && expiresAt <= _clock.GetUtcNow().UtcDateTime.Add(RefreshMargin)
            );
        if (!expiring)
            return access.Value.Value;

        if (!await ShouldAttemptRefreshAsync(connectionId, cancellationToken))
        {
            _logger.LogDebug(
                "Skipping Kick refresh for connection {ConnectionId}: needs_reauth or backing off",
                connectionId
            );
            return null;
        }

        string? refreshed = await RefreshAsync(connectionId, cancellationToken);
        if (refreshed is null)
            return null;

        _rejections.Remember(refreshed, connectionId);
        return refreshed;
    }

    /// <summary>
    /// Retry-storm guard for the routine "is my token still good" refresh check
    /// (<see cref="Identity.RefreshBackoffPolicy"/>). A deliberate re-auth does not go through this routine
    /// path at all — it calls <see cref="IIntegrationTokenVault.StoreTokensAsync"/> directly.
    /// </summary>
    private async Task<bool> ShouldAttemptRefreshAsync(Guid connectionId, CancellationToken ct)
    {
        IntegrationConnectionStatusSnapshot? connection = await _db
            .IntegrationConnections.AsNoTracking()
            .Where(c => c.Id == connectionId)
            .Select(c => new IntegrationConnectionStatusSnapshot(
                c.Status,
                c.ConsecutiveFailureCount,
                c.LastErrorAt
            ))
            .FirstOrDefaultAsync(ct);
        return connection is not null
            && Identity.RefreshBackoffPolicy.AllowsAttempt(
                connection.Status,
                connection.ConsecutiveFailureCount,
                connection.LastErrorAt,
                _clock.GetUtcNow().UtcDateTime
            );
    }

    private sealed record IntegrationConnectionStatusSnapshot(
        string Status,
        int ConsecutiveFailureCount,
        DateTime? LastErrorAt
    );

    private async Task<string?> RefreshAsync(Guid connectionId, CancellationToken ct)
    {
        // S036 — serialize refreshes of the SAME connection. Kick is OAuth 2.1 and rotates the refresh token
        // on every grant, so a second concurrent caller posting the token the first caller already spent
        // would fail (or worse, a race could vault the loser's stale pair over the winner's). A different
        // connection refreshing concurrently uses a different key and is unaffected.
        using IDisposable gate = await _refreshGate.AcquireAsync($"kick:{connectionId}", ct);

        // Re-check under the gate: another caller may have already refreshed this connection while we waited.
        Result<DecryptedTokenDto> current = await _vault.GetAccessTokenAsync(connectionId, ct);
        if (
            current is { IsSuccess: true, Value: { IsExpired: false, ExpiresAt: { } expiresAt } }
            && expiresAt > _clock.GetUtcNow().UtcDateTime.Add(RefreshMargin)
        )
            return current.Value.Value;

        Result<DecryptedTokenDto> refresh = await _vault.GetRefreshTokenAsync(connectionId, ct);
        if (refresh.IsFailure)
            return null;

        SystemAppCredentials? app = await _credentials.GetAsync(AuthEnums.LoginProvider.Kick, ct);
        if (app is null)
        {
            _logger.LogWarning("Kick credentials are not configured — cannot refresh");
            return null;
        }

        using FormUrlEncodedContent form = new(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh.Value.Value,
                ["client_id"] = app.ClientId,
                ["client_secret"] = app.ClientSecret,
            }
        );

        try
        {
            HttpResponseMessage response = await _http.PostAsync(TokenEndpoint, form, ct);
            if (!response.IsSuccessStatusCode)
            {
                await Identity.OAuthRefreshRejection.RecordAsync(
                    _vault,
                    connectionId,
                    response,
                    $"Kick refresh failed ({(int)response.StatusCode})",
                    ct
                );
                return null;
            }

            KickTokenResponse? token = await response.Content.ReadFromJsonAsync<KickTokenResponse>(
                cancellationToken: ct
            );
            if (token is null || string.IsNullOrEmpty(token.AccessToken))
            {
                await _vault.MarkTransientRefreshFailureAsync(
                    connectionId,
                    "Kick refresh returned an unexpected body",
                    ct
                );
                return null;
            }

            // OAuth 2.1 rotation: the OLD refresh token is now dead — vault the NEW pair atomically.
            await _vault.StoreTokensAsync(
                connectionId,
                new(
                    token.AccessToken,
                    token.RefreshToken,
                    AppToken: null,
                    AccessExpiresAt: _clock.GetUtcNow().UtcDateTime.AddSeconds(token.ExpiresIn)
                ),
                grantedScopes: null,
                ct
            );

            _logger.LogInformation(
                "Refreshed Kick token for connection {ConnectionId}",
                connectionId
            );
            return token.AccessToken;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Kick token refresh threw for connection {ConnectionId}",
                connectionId
            );
            await _vault.MarkTransientRefreshFailureAsync(
                connectionId,
                $"Kick refresh threw {ex.GetType().Name}",
                ct
            );
            return null;
        }
    }

    private sealed class KickTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }
}
