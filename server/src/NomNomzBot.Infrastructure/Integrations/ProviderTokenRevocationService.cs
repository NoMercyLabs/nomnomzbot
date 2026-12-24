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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// Posts the stored access token to the provider's revoke endpoint. Kick and Google (YouTube) read it from
/// the descriptor registry; Twitch and Discord are not OAuth-registry providers, so their endpoints live here.
/// The app credentials come from the same resolver the connect flow used (the channel's own app first).
/// </summary>
public sealed class ProviderTokenRevocationService : IProviderTokenRevocationService
{
    private const string TwitchRevokeEndpoint = "https://id.twitch.tv/oauth2/revoke";
    private const string DiscordRevokeEndpoint = "https://discord.com/api/oauth2/token/revoke";
    private const string TwitchBotProvider = AuthEnums.IntegrationProvider.Twitch + "_bot";

    private readonly IOAuthProviderRegistry _registry;
    private readonly IIntegrationTokenVault _vault;
    private readonly IChannelCredentialsResolver _credentials;
    private readonly HttpClient _http;
    private readonly ILogger<ProviderTokenRevocationService> _logger;

    public ProviderTokenRevocationService(
        IOAuthProviderRegistry registry,
        IIntegrationTokenVault vault,
        IChannelCredentialsResolver credentials,
        IHttpClientFactory httpClientFactory,
        ILogger<ProviderTokenRevocationService> logger
    )
    {
        _registry = registry;
        _vault = vault;
        _credentials = credentials;
        _http = httpClientFactory.CreateClient("integration-oauth");
        _logger = logger;
    }

    public bool CanRevokeAtProvider(string provider) => RevokeEndpointFor(provider) is not null;

    public async Task<Result> RevokeAtProviderAsync(
        Guid broadcasterId,
        Guid connectionId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        string? endpoint = RevokeEndpointFor(provider);
        if (endpoint is null)
            return Result.Success(); // No revoke endpoint documented: nothing to call.

        try
        {
            Result<DecryptedTokenDto> token = await _vault.GetAccessTokenAsync(
                connectionId,
                cancellationToken
            );
            if (token.IsFailure)
                return Failed(provider, "the stored token could not be read", null);

            Result<SystemAppCredentials> app = await _credentials.ResolveAsync(
                broadcasterId,
                CredentialsKey(provider),
                cancellationToken
            );
            if (app.IsFailure)
                return Failed(provider, "the app credentials are not configured", null);

            using HttpRequestMessage request = BuildRequest(
                provider,
                endpoint,
                token.Value.Value,
                app.Value
            );
            using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode switch
            {
                true => Result.Success(),
                false => Failed(
                    provider,
                    $"the provider answered {(int)response.StatusCode}",
                    null
                ),
            };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(provider, "the revoke call failed", ex);
        }
    }

    private string? RevokeEndpointFor(string provider) =>
        provider switch
        {
            AuthEnums.IntegrationProvider.Twitch or TwitchBotProvider => TwitchRevokeEndpoint,
            AuthEnums.IntegrationProvider.Discord => DiscordRevokeEndpoint,
            _ => DescriptorFor(provider)?.RevokeEndpoint,
        };

    /// <summary>The bot's own Twitch connection and a Kick bot ride the same OAuth app as their main provider.</summary>
    private string CredentialsKey(string provider) =>
        provider switch
        {
            TwitchBotProvider => AuthEnums.IntegrationProvider.Twitch,
            _ => DescriptorFor(provider)?.CredentialsProvider ?? provider,
        };

    private OAuthProviderDescriptor? DescriptorFor(string provider)
    {
        Result<OAuthProviderDescriptor> descriptor = _registry.Resolve(provider, Guid.Empty);
        return descriptor.IsSuccess ? descriptor.Value : null;
    }

    private static HttpRequestMessage BuildRequest(
        string provider,
        string endpoint,
        string token,
        SystemAppCredentials app
    )
    {
        if (provider is AuthEnums.IntegrationProvider.Kick or AuthEnums.IntegrationProvider.KickBot)
        {
            // Kick documents token + token_type_hint as query parameters of the revoke call.
            string query = $"?token={Uri.EscapeDataString(token)}&token_type_hint=access_token";
            return new(HttpMethod.Post, endpoint + query);
        }

        Dictionary<string, string> form = new() { ["token"] = token };
        if (provider is AuthEnums.IntegrationProvider.Twitch or TwitchBotProvider)
            form["client_id"] = app.ClientId;
        if (provider == AuthEnums.IntegrationProvider.Discord)
        {
            form["client_id"] = app.ClientId;
            form["client_secret"] = app.ClientSecret;
            form["token_type_hint"] = "access_token";
        }

        return new(HttpMethod.Post, endpoint) { Content = new FormUrlEncodedContent(form) };
    }

    private Result Failed(string provider, string why, Exception? ex)
    {
        _logger.LogWarning(ex, "Provider revoke failed for {Provider}: {Why}", provider, why);
        return Result.Failure(
            $"Could not revoke the {provider} token at the provider: {why}.",
            "PROVIDER_REVOKE_FAILED"
        );
    }
}
