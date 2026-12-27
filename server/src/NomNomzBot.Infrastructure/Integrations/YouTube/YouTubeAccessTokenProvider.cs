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

using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Integrations.YouTube;

/// <summary>
/// <see cref="IYouTubeAccessTokenProvider"/> over the vaulted YouTube connection (S036c-b): the
/// non-revoked <c>IntegrationConnection</c> for <c>(BroadcasterId, Provider=youtube)</c> is the sole
/// custody path — no reader anywhere reaches into the legacy <c>Service</c> row any more (S036c-a's
/// seeder backfilled every pre-existing row into the vault). An expiring token refreshes against
/// Google's token endpoint using the channel's resolved (BYOC-or-system) app credentials; Google does
/// NOT rotate the refresh token on a refresh grant, so only the access token + expiry are re-vaulted —
/// the stored refresh token is left untouched (<c>StoreTokensDto.RefreshToken: null</c> is a no-op write
/// for that field, per <see cref="IIntegrationTokenVault.StoreTokensAsync"/>).
/// </summary>
public sealed class YouTubeAccessTokenProvider : IYouTubeAccessTokenProvider
{
    private const string GoogleTokenEndpoint = "https://oauth2.googleapis.com/token";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly IApplicationDbContext _db;
    private readonly IIntegrationTokenVault _vault;
    private readonly IChannelCredentialsResolver _channelCredentials;
    private readonly TimeProvider _timeProvider;
    private readonly HttpClient _http;
    private readonly ILogger<YouTubeAccessTokenProvider> _logger;
    private readonly IConnectionRefreshGate _refreshGate;
    private readonly IProviderTokenRejections _rejections;

    public YouTubeAccessTokenProvider(
        IApplicationDbContext db,
        IIntegrationTokenVault vault,
        IChannelCredentialsResolver channelCredentials,
        TimeProvider timeProvider,
        IHttpClientFactory httpClientFactory,
        ILogger<YouTubeAccessTokenProvider> logger,
        IConnectionRefreshGate refreshGate,
        IProviderTokenRejections rejections
    )
    {
        _rejections = rejections;
        _db = db;
        _vault = vault;
        _channelCredentials = channelCredentials;
        _timeProvider = timeProvider;
        _http = httpClientFactory.CreateClient(AuthEnums.IntegrationProvider.YouTube);
        _logger = logger;
        _refreshGate = refreshGate;
    }

    public async Task<string?> GetAccessTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // The channel's own connection first, else the one of the streamer's main channel.
        Guid holderId = broadcasterId;
        Guid? connectionId = await ResolveConnectionIdAsync(holderId, cancellationToken);
        if (connectionId is null)
        {
            holderId = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
            connectionId = await ResolveConnectionIdAsync(holderId, cancellationToken);
        }
        if (connectionId is null)
        {
            _logger.LogDebug(
                "No YouTube connection vaulted for broadcaster {BroadcasterId}",
                broadcasterId
            );
            return null;
        }

        Result<DecryptedTokenDto> access = await _vault.GetAccessTokenAsync(
            connectionId.Value,
            cancellationToken
        );
        if (access.IsFailure)
            return null;
        _rejections.Remember(access.Value.Value, connectionId.Value);

        bool expiring =
            access.Value.IsExpired
            || (
                access.Value.ExpiresAt is { } expiresAt
                && expiresAt <= _timeProvider.GetUtcNow().UtcDateTime.Add(RefreshMargin)
            );
        if (!expiring)
            return access.Value.Value;

        if (!await ShouldAttemptRefreshAsync(connectionId.Value, cancellationToken))
        {
            _logger.LogDebug(
                "Skipping YouTube refresh for connection {ConnectionId}: needs_reauth or backing off",
                connectionId.Value
            );
            return null;
        }

        // A refresh token only works with the app credentials of the channel that holds the connection.
        string? refreshed = await RefreshTokenAsync(
            holderId,
            connectionId.Value,
            cancellationToken
        );
        if (refreshed is not null)
            _rejections.Remember(refreshed, connectionId.Value);
        return refreshed;
    }

    /// <summary>
    /// Retry-storm guard for the routine refresh check (<see cref="RefreshBackoffPolicy"/>). A deliberate
    /// re-auth does not go through this path — it calls <see cref="IIntegrationTokenVault.StoreTokensAsync"/>.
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
            && RefreshBackoffPolicy.AllowsAttempt(
                connection.Status,
                connection.ConsecutiveFailureCount,
                connection.LastErrorAt,
                _timeProvider.GetUtcNow().UtcDateTime
            );
    }

    private sealed record IntegrationConnectionStatusSnapshot(
        string Status,
        int ConsecutiveFailureCount,
        DateTime? LastErrorAt
    );

    private async Task<Guid?> ResolveConnectionIdAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        var connection = await _db
            .IntegrationConnections.Where(c =>
                c.BroadcasterId == broadcasterId
                && c.Provider == AuthEnums.IntegrationProvider.YouTube
                && c.Status != AuthEnums.IntegrationStatus.Revoked
            )
            .OrderByDescending(c => c.ConnectedAt)
            .Select(c => new { c.Id })
            .FirstOrDefaultAsync(cancellationToken);
        return connection?.Id;
    }

    private async Task<string?> RefreshTokenAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        // S036 — serialize refreshes of the SAME YouTube connection. Google does not invalidate the prior
        // refresh token on a refresh grant, but two concurrent callers still each burn a quota-limited
        // request and could interleave the vault writes; gate them to exactly one HTTP call.
        using IDisposable gate = await _refreshGate.AcquireAsync(
            $"youtube:{connectionId}",
            cancellationToken
        );

        // Re-check under the gate: another caller may already have refreshed this connection while we waited.
        Result<DecryptedTokenDto> current = await _vault.GetAccessTokenAsync(
            connectionId,
            cancellationToken
        );
        if (
            current is { IsSuccess: true, Value: { IsExpired: false, ExpiresAt: { } expiresAt } }
            && expiresAt > _timeProvider.GetUtcNow().UtcDateTime.Add(RefreshMargin)
        )
            return current.Value.Value;

        Result<DecryptedTokenDto> refresh = await _vault.GetRefreshTokenAsync(
            connectionId,
            cancellationToken
        );
        if (refresh.IsFailure)
            return null;

        Result<SystemAppCredentials> appResult = await _channelCredentials.ResolveAsync(
            broadcasterId,
            AuthEnums.IntegrationProvider.YouTube,
            cancellationToken
        );
        if (appResult.IsFailure)
        {
            _logger.LogWarning(
                "YouTube credentials not configured for broadcaster {BroadcasterId}",
                broadcasterId
            );
            return null;
        }
        SystemAppCredentials app = appResult.Value;

        FormUrlEncodedContent form = new(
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
            HttpResponseMessage response = await _http.PostAsync(
                GoogleTokenEndpoint,
                form,
                cancellationToken
            );
            if (!response.IsSuccessStatusCode)
            {
                RefreshRejection rejection = await OAuthRefreshRejection.RecordAsync(
                    _vault,
                    connectionId,
                    response,
                    $"YouTube refresh failed ({(int)response.StatusCode})",
                    cancellationToken
                );
                _logger.LogWarning(
                    "YouTube token refresh failed for {BroadcasterId}: {Status} ({RejectionKind}, OAuth error {OAuthError})",
                    broadcasterId,
                    response.StatusCode,
                    rejection.Kind,
                    rejection.ErrorCode ?? "none"
                );
                return null;
            }

            GoogleTokenResponse? json =
                await response.Content.ReadFromJsonAsync<GoogleTokenResponse>(
                    cancellationToken: cancellationToken
                );
            if (json is null)
            {
                await _vault.MarkTransientRefreshFailureAsync(
                    connectionId,
                    "YouTube refresh returned an unexpected body",
                    cancellationToken
                );
                return null;
            }

            // Google does not rotate refresh tokens on a refresh grant — RefreshToken: null leaves the
            // vaulted one untouched; only the access token + expiry are re-sealed.
            await _vault.StoreTokensAsync(
                connectionId,
                new(
                    json.AccessToken,
                    RefreshToken: null,
                    AppToken: null,
                    _timeProvider.GetUtcNow().UtcDateTime.AddSeconds(json.ExpiresIn)
                ),
                grantedScopes: null,
                cancellationToken
            );

            _logger.LogInformation("Refreshed YouTube token for {BroadcasterId}", broadcasterId);
            return json.AccessToken;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Exception refreshing YouTube token for {BroadcasterId}",
                broadcasterId
            );
            await _vault.MarkTransientRefreshFailureAsync(
                connectionId,
                $"YouTube refresh threw {ex.GetType().Name}",
                cancellationToken
            );
            return null;
        }
    }

    private sealed class GoogleTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = null!;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }
}
