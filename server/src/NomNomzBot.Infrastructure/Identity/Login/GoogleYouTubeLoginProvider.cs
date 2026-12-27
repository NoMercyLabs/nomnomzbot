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
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity.Login;

/// <summary>
/// The Google/YouTube login provider (platform-identity §3.2), by redirect (auth code + PKCE) and by device
/// code. Both prove the OpenID identity (sub/name/picture). A plain sign-in drops the token: it reads nothing
/// later. Only a redirect token with every streamer permission goes along with the proof.
/// Mirrors the descriptor entry (<c>LoginProviderRegistry</c>, feature-flag <c>use_youtube_login</c>) and
/// funnels a proven identity through the generic <see cref="IExternalLoginService"/>.
/// </summary>
public sealed class GoogleYouTubeLoginProvider : ILoginIdentityProvider, IAuthCodeLoginProvider
{
    private const string AuthorizeEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string DeviceCodeEndpoint = "https://oauth2.googleapis.com/device/code";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string UserInfoEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
    private const string DeviceCodeGrantType = "urn:ietf:params:oauth:grant-type:device_code";

    private static readonly string[] LoginScopes = ["openid", "profile"];

    private readonly HttpClient _http;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly TimeProvider _clock;
    private readonly IReadOnlyList<string> _streamerScopes;

    public GoogleYouTubeLoginProvider(
        IHttpClientFactory httpClientFactory,
        ISystemCredentialsProvider credentials,
        IOAuthProviderRegistry providers,
        TimeProvider clock
    )
    {
        _http = httpClientFactory.CreateClient("integration-oauth");
        _credentials = credentials;
        _clock = clock;
        _streamerScopes = StreamerScopes.For(providers, AuthEnums.LoginProvider.YouTube);
    }

    public string Key => AuthEnums.LoginProvider.YouTube;

    public async Task<Result<Uri>> BuildAuthorizeUrlAsync(
        string state,
        string redirectUri,
        string codeChallenge,
        CancellationToken cancellationToken = default,
        bool forStreamer = false
    )
    {
        string? clientId = await _credentials.GetClientIdAsync(
            AuthEnums.LoginProvider.YouTube,
            cancellationToken
        );
        if (clientId is null)
            return Result.Failure<Uri>("YouTube login is not configured.", "SERVICE_UNAVAILABLE");

        Uri authorizeUrl = PkceAuthorizeUrl.Build(
            AuthorizeEndpoint,
            clientId,
            redirectUri,
            forStreamer ? [.. LoginScopes.Union(_streamerScopes)] : LoginScopes,
            state,
            codeChallenge
        );
        if (!forStreamer)
            return Result.Success(authorizeUrl);

        // Google gives a refresh token only for offline access, and again only after a new permission screen.
        return Result.Success(new Uri($"{authorizeUrl}&access_type=offline&prompt=consent"));
    }

    public async Task<Result<ExternalIdentityProof>> ExchangeCodeAsync(
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken cancellationToken = default
    )
    {
        SystemAppCredentials? app = await _credentials.GetAsync(
            AuthEnums.LoginProvider.YouTube,
            cancellationToken
        );
        if (app is null)
            return Result.Failure<ExternalIdentityProof>(
                "YouTube login is not configured.",
                "SERVICE_UNAVAILABLE"
            );

        using FormUrlEncodedContent content = new(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = app.ClientId,
                ["client_secret"] = app.ClientSecret,
                ["redirect_uri"] = redirectUri,
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
            }
        );
        HttpResponseMessage response = await _http.PostAsync(
            TokenEndpoint,
            content,
            cancellationToken
        );
        if (!response.IsSuccessStatusCode)
            return Result.Failure<ExternalIdentityProof>(
                "YouTube token exchange failed.",
                "SERVICE_UNAVAILABLE"
            );

        LoginTokenResponse? token = await response.Content.ReadFromJsonAsync<LoginTokenResponse>(
            cancellationToken
        );
        if (token is null || string.IsNullOrEmpty(token.AccessToken))
            return Result.Failure<ExternalIdentityProof>(
                "YouTube returned an unexpected token response.",
                "SERVICE_UNAVAILABLE"
            );

        Result<ExternalIdentityProof> proof = await ProveIdentityAsync(
            token.AccessToken,
            cancellationToken
        );
        if (proof.IsFailure)
            return proof;

        StreamerGrant? grant = StreamerScopes.GrantIn(
            token,
            _streamerScopes,
            app.ClientId,
            _clock.GetUtcNow().UtcDateTime
        );
        return Result.Success(proof.Value with { Grant = grant });
    }

    public async Task<Result<DeviceCodeStartDto>> StartDeviceAsync(
        CancellationToken cancellationToken = default
    )
    {
        string? clientId = await _credentials.GetClientIdAsync(
            AuthEnums.LoginProvider.YouTube,
            cancellationToken
        );
        if (clientId is null)
            return Result.Failure<DeviceCodeStartDto>(
                "YouTube login is not configured.",
                "SERVICE_UNAVAILABLE"
            );

        using FormUrlEncodedContent content = new(
            new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["scope"] = string.Join(' ', LoginScopes),
            }
        );
        HttpResponseMessage response = await _http.PostAsync(
            DeviceCodeEndpoint,
            content,
            cancellationToken
        );
        if (!response.IsSuccessStatusCode)
            return Result.Failure<DeviceCodeStartDto>(
                "YouTube device authorization could not be started.",
                "SERVICE_UNAVAILABLE"
            );

        DeviceCodeResponse? body = await response.Content.ReadFromJsonAsync<DeviceCodeResponse>(
            cancellationToken
        );
        if (body is null || string.IsNullOrEmpty(body.DeviceCode))
            return Result.Failure<DeviceCodeStartDto>(
                "YouTube returned an unexpected device authorization response.",
                "SERVICE_UNAVAILABLE"
            );

        return Result.Success(
            new DeviceCodeStartDto(
                body.DeviceCode,
                body.UserCode,
                body.VerificationUrl,
                body.Interval,
                body.ExpiresIn
            )
        );
    }

    public async Task<Result<ExternalIdentityProof>> PollDeviceAsync(
        string deviceCode,
        CancellationToken cancellationToken = default
    )
    {
        SystemAppCredentials? app = await _credentials.GetAsync(
            AuthEnums.LoginProvider.YouTube,
            cancellationToken
        );
        if (app is null)
            return Result.Failure<ExternalIdentityProof>(
                "YouTube login is not configured.",
                "SERVICE_UNAVAILABLE"
            );

        using FormUrlEncodedContent content = new(
            new Dictionary<string, string>
            {
                ["client_id"] = app.ClientId,
                ["client_secret"] = app.ClientSecret,
                ["device_code"] = deviceCode,
                ["grant_type"] = DeviceCodeGrantType,
            }
        );
        HttpResponseMessage response = await _http.PostAsync(
            TokenEndpoint,
            content,
            cancellationToken
        );

        // Google carries the continuation/terminal signal in the JSON body (with a 4xx status), so the body is
        // read regardless of status code: either an "error" to map, or the issued "access_token".
        LoginTokenResponse? token = await response.Content.ReadFromJsonAsync<LoginTokenResponse>(
            cancellationToken
        );
        if (token is null)
            return Result.Failure<ExternalIdentityProof>(
                "YouTube returned an unexpected token response.",
                DeviceLoginStatus.Error
            );

        if (!string.IsNullOrEmpty(token.Error))
            return MapError(token.Error);

        if (string.IsNullOrEmpty(token.AccessToken))
            return Result.Failure<ExternalIdentityProof>(
                "YouTube returned neither an error nor an access token.",
                DeviceLoginStatus.Error
            );

        return await ProveIdentityAsync(token.AccessToken, cancellationToken);
    }

    private async Task<Result<ExternalIdentityProof>> ProveIdentityAsync(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        UserInfoResponse? identity = await FetchUserInfoAsync(accessToken, cancellationToken);
        if (identity is null || string.IsNullOrEmpty(identity.Sub))
            return Result.Failure<ExternalIdentityProof>(
                "Failed to read the YouTube account identity.",
                DeviceLoginStatus.Error
            );

        return Result.Success(
            new ExternalIdentityProof(
                AuthEnums.LoginProvider.YouTube,
                identity.Sub,
                identity.Name ?? identity.Sub,
                identity.Name,
                identity.Picture,
                ConnectionId: null
            )
        );
    }

    private async Task<UserInfoResponse?> FetchUserInfoAsync(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        using HttpRequestMessage request = new(HttpMethod.Get, UserInfoEndpoint);
        request.Headers.Add("Authorization", $"Bearer {accessToken}");
        HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<UserInfoResponse>(cancellationToken);
    }

    private static Result<ExternalIdentityProof> MapError(string error) =>
        error switch
        {
            "authorization_pending" => Result.Failure<ExternalIdentityProof>(
                "Authorization is still pending.",
                DeviceLoginStatus.Pending
            ),
            "slow_down" => Result.Failure<ExternalIdentityProof>(
                "Polling too fast — slow down.",
                DeviceLoginStatus.SlowDown
            ),
            "expired_token" or "expired" => Result.Failure<ExternalIdentityProof>(
                "The device code has expired.",
                DeviceLoginStatus.Expired
            ),
            "access_denied" => Result.Failure<ExternalIdentityProof>(
                "Authorization was denied.",
                DeviceLoginStatus.Denied
            ),
            _ => Result.Failure<ExternalIdentityProof>(
                $"YouTube login failed: {error}.",
                DeviceLoginStatus.Error
            ),
        };

    private sealed class DeviceCodeResponse
    {
        [JsonPropertyName("device_code")]
        public string DeviceCode { get; set; } = string.Empty;

        [JsonPropertyName("user_code")]
        public string UserCode { get; set; } = string.Empty;

        [JsonPropertyName("verification_url")]
        public string VerificationUrl { get; set; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("interval")]
        public int Interval { get; set; }
    }

    private sealed class UserInfoResponse
    {
        [JsonPropertyName("sub")]
        public string? Sub { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("picture")]
        public string? Picture { get; set; }
    }
}
