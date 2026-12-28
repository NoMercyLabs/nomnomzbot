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
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The Discord bot-install OAuth flow (discord.md §5). Discord is not an ordinary user-resource provider (it
/// carries a guild authorization), so it is excluded from the generic descriptor-driven vaulted flow
/// (<see cref="IntegrationOAuthController"/>) by design (integrations-oauth §0). This controller owns the
/// <c>/connect</c> start + the anonymous callback; the callback parses the token response into a
/// <see cref="DiscordGuildOAuthResult"/> and delegates ALL persistence to <see cref="IDiscordGuildService"/>,
/// which vaults the bot token through <c>IIntegrationTokenVault</c> (no plaintext) and records the both-opt-in
/// guild link. No persistence is done inline here.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Tags("Integration OAuth")]
public class DiscordOAuthController : BaseController
{
    // identify + connections: who is installing, and which Twitch account Discord has linked to them.
    // applications.commands: slash commands, asked for now so a server never needs a second invite.
    private const string DiscordScopes = "bot applications.commands guilds identify connections";

    // What the bot asks for when it joins: Create Invite 0x1 (the !discord link), View Channel 0x400, Send Messages
    // 0x800, Embed Links 0x4000, Read Message History 0x10000, Mention Everyone 0x20000 (the live ping reaches a role
    // that is not mentionable) and Manage Roles 0x10000000 (live role, and access to a channel that hides it).
    private const ulong BotPermissions =
        0x1 | 0x400 | 0x800 | 0x4000 | 0x10000 | 0x20000 | 0x10000000;

    private readonly ISystemCredentialsProvider _credentials;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<DiscordOAuthController> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IDiscordOAuthStateService _oauthState;
    private readonly IDiscordGuildService _discord;

    public DiscordOAuthController(
        ISystemCredentialsProvider credentials,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ILogger<DiscordOAuthController> logger,
        TimeProvider timeProvider,
        IDiscordOAuthStateService oauthState,
        IDiscordGuildService discord
    )
    {
        _credentials = credentials;
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _timeProvider = timeProvider;
        _oauthState = oauthState;
        _discord = discord;
    }

    /// <summary>
    /// Start the Discord OAuth flow — redirects to Discord's authorization page with bot + guilds scopes.
    /// Pass <paramref name="redirect_uri"/> for the desktop client's loopback listener (RFC-8252): the callback
    /// then redirects there with a success/error marker so the listener completes. The web/SPA client omits it
    /// and gets the frontend redirect instead.
    /// </summary>
    [StreamerSettings]
    [HttpGet("channels/{channelId}/integrations/discord/callback/start")]
    [AllowAnonymous]
    public async Task<IActionResult> StartDiscordOAuth(
        string channelId,
        [FromQuery] string? redirect_uri,
        CancellationToken ct
    )
    {
        // Bound the post-auth redirect to the open-redirect policy (blank / app scheme / loopback only) so a
        // crafted link cannot bounce the connect result to an attacker-controlled host.
        if (!ClientRedirectPolicy.IsAllowed(redirect_uri))
            return BadRequestResponse("Disallowed redirect_uri.");

        string? clientId = await _credentials.GetClientIdAsync("discord", ct);
        if (string.IsNullOrEmpty(clientId))
            // Same distinguishable code as the generic vaulted flow's ChannelCredentialsResolver
            // (PROVIDER_NOT_CONFIGURED) so the dashboard can route to the BYOC onboarding dialog here too,
            // instead of surfacing a raw error — Discord is bespoke (guild install), but "no app client yet"
            // is the same client-actionable state as every other provider.
            return BadRequestResponse(
                "Discord client ID is not configured. Add a Configuration row with Key='discord.client_id'.",
                "PROVIDER_NOT_CONFIGURED"
            );

        string baseUrl = Request.ResolvePublicOrigin(_config);
        string redirectUri = $"{baseUrl}/api/v1/integrations/discord/callback";

        // Single-use, server-side CSRF state nonce (the channel id + optional loopback redirect are held
        // server-side, never in the query string) so a forged callback cannot bind a Discord guild to a
        // channel the caller did not choose, nor bounce the result to an unvetted target.
        string state = await _oauthState.IssueAsync(new(channelId, redirect_uri), ct);

        string authUrl =
            "https://discord.com/api/oauth2/authorize"
            + $"?client_id={Uri.EscapeDataString(clientId)}"
            + "&response_type=code"
            + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}"
            + $"&scope={Uri.EscapeDataString(DiscordScopes)}"
            // The bot joins a SERVER, so request the guild-install context explicitly (integration_type=0 =
            // GUILD_INSTALL). Without it, an app that also offers user-install fails Discord's authorize with
            // "installation type not supported for this application." (The app must also enable Guild Install.)
            + "&integration_type=0"
            + $"&permissions={BotPermissions}"
            + $"&state={Uri.EscapeDataString(state)}";

        return Redirect(authUrl);
    }

    /// <summary>
    /// Handle the Discord OAuth callback. Exchanges the authorization code for tokens, parses the response into
    /// a <see cref="DiscordGuildOAuthResult"/>, and delegates persistence to <see cref="IDiscordGuildService"/>
    /// (which vaults the bot token and records the guild link). No persistence is done inline.
    /// </summary>
    [HttpGet("integrations/discord/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> HandleDiscordCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken ct
    )
    {
        // Consume the single-use nonce; a missing, expired, or forged state is rejected, and the channel id +
        // optional loopback redirect come only from the server-side payload, never the query string.
        DiscordOAuthFlowState? flowState = await _oauthState.ConsumeAsync(state, ct);
        string? channelId = flowState?.ChannelId;
        string? loopbackRedirect = flowState?.RedirectUri;
        if (string.IsNullOrEmpty(channelId))
            return FailureResult(loopbackRedirect, "invalid_state");

        if (!Guid.TryParse(channelId, out Guid tenantId))
            return FailureResult(loopbackRedirect, "invalid_state");

        // Pressing Cancel on Discord's page sends back error=access_denied and no code.
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
            return FailureResult(
                loopbackRedirect,
                error == "access_denied" ? "access_denied" : "authorization_failed"
            );

        // The provider opens the sealed secret; the stored text itself is ciphertext Discord would refuse.
        SystemAppCredentials? app = await _credentials.GetAsync("discord", ct);
        string? clientId = app?.ClientId;
        string? clientSecret = app?.ClientSecret;

        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            return FailureResult(loopbackRedirect, "credentials_unconfigured");

        // The token exchange's redirect_uri must match, byte for byte, the one sent at /start. Discord redirects
        // back through the same proxy/tunnel, so the same shared resolver yields the same public origin here.
        string baseUrl = Request.ResolvePublicOrigin(_config);
        string redirectUri = $"{baseUrl}/api/v1/integrations/discord/callback";

        using HttpClient client = _httpClientFactory.CreateClient();

        using FormUrlEncodedContent tokenRequest = new(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            }
        );

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsync(
                "https://discord.com/api/oauth2/token",
                tokenRequest,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to exchange Discord authorization code");
            return FailureResult(loopbackRedirect, "token_endpoint_unreachable");
        }

        if (!response.IsSuccessStatusCode)
        {
            string errorBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError(
                "Discord token exchange failed: {Status} {Body}",
                response.StatusCode,
                errorBody
            );
            return FailureResult(loopbackRedirect, "token_exchange_failed");
        }

        using JsonDocument tokenDoc = JsonDocument.Parse(
            await response.Content.ReadAsStreamAsync(ct)
        );
        JsonElement root = tokenDoc.RootElement;

        string? accessToken = root.TryGetProperty("access_token", out JsonElement atProp) switch
        {
            true => atProp.GetString(),
            false => null,
        };
        if (string.IsNullOrEmpty(accessToken))
            return FailureResult(loopbackRedirect, "no_access_token");

        string? refreshToken = root.TryGetProperty("refresh_token", out JsonElement rtProp) switch
        {
            true => rtProp.GetString(),
            false => null,
        };
        int expiresIn = root.TryGetProperty("expires_in", out JsonElement expProp) switch
        {
            true => expProp.GetInt32(),
            false => 604800,
        };
        string? guildId =
            root.TryGetProperty("guild", out JsonElement guildProp)
            && guildProp.TryGetProperty("id", out JsonElement guildIdProp)
                ? guildIdProp.GetString()
                : null;
        string? guildName =
            root.TryGetProperty("guild", out JsonElement guildProp2)
            && guildProp2.TryGetProperty("name", out JsonElement guildNameProp)
                ? guildNameProp.GetString()
                : null;

        if (string.IsNullOrEmpty(guildId))
            return FailureResult(loopbackRedirect, "no_guild");

        // Discord itself knows which Twitch account is linked to the installer's profile; reading that link lets
        // the live role go to the streamer's own account without anyone picking themselves from a list.
        (string? installerId, List<string> linkedTwitchIds) = await ReadInstallerLinksAsync(
            client,
            accessToken,
            ct
        );

        // Parse the token response into the spec's DiscordGuildOAuthResult and hand ALL persistence to the
        // guild service: it vaults the bot token (no plaintext) and records the both-opt-in guild link.
        DiscordGuildOAuthResult oauth = new(
            guildId,
            guildName,
            accessToken,
            refreshToken,
            _timeProvider.GetUtcNow().UtcDateTime.AddSeconds(expiresIn),
            DiscordScopes.Split(' '),
            installerId,
            linkedTwitchIds
        );

        Result<DiscordGuildConnectionDto> upsert = await _discord.UpsertFromOAuthAsync(
            tenantId,
            oauth,
            ct
        );
        if (upsert.IsFailure)
        {
            _logger.LogError(
                "Discord guild link failed for channel {ChannelId}: {Error}",
                channelId,
                upsert.ErrorMessage
            );
            return FailureResult(loopbackRedirect, "guild_link_failed");
        }

        _logger.LogInformation(
            "Discord OAuth completed for channel {ChannelId}, guild {GuildId}",
            channelId,
            guildId
        );

        // Desktop client: bounce back to its loopback listener with the success marker so the connect completes.
        if (!string.IsNullOrWhiteSpace(loopbackRedirect))
            return Redirect(AppendQuery(loopbackRedirect, "discord_connected=true"));

        // Web/SPA client: bounce through /oauth-relay (same seam as the generic integration + bot-connect
        // callbacks, resolved from the public/forwarded origin like the rest of this flow). As a popup it
        // postMessages the opener and closes; full-page it falls back to the app root, where the Integrations
        // screen re-reads connection status. The previous "/(dashboard)/..." target embedded a frontend
        // route-GROUP folder literal that the hash-routed Wasm app cannot match, so it rendered a black screen.
        return Redirect(
            $"{baseUrl}/oauth-relay?discord_connected=true&return={Uri.EscapeDataString(DiscordPagePath)}"
        );
    }

    private const string DiscordPagePath = "/app/settings/discord";

    /// <summary>
    /// The installer's Discord user id and the Twitch account ids linked to their profile
    /// (<c>users/@me</c> and <c>users/@me/connections</c>, scopes <c>identify</c> + <c>connections</c>). Best
    /// effort: Discord refusing either read leaves the id null / the list empty, and the bot is still added.
    /// </summary>
    private async Task<(string? InstallerId, List<string> LinkedTwitchIds)> ReadInstallerLinksAsync(
        HttpClient client,
        string accessToken,
        CancellationToken ct
    )
    {
        string? installerId = null;
        List<string> linkedTwitchIds = [];
        try
        {
            using HttpRequestMessage userRequest = new(
                HttpMethod.Get,
                "https://discord.com/api/v10/users/@me"
            );
            userRequest.Headers.Authorization = new("Bearer", accessToken);
            using HttpResponseMessage userResponse = await client.SendAsync(userRequest, ct);
            if (userResponse.IsSuccessStatusCode)
            {
                using JsonDocument user = JsonDocument.Parse(
                    await userResponse.Content.ReadAsStreamAsync(ct)
                );
                installerId = user.RootElement.TryGetProperty("id", out JsonElement id) switch
                {
                    true => id.GetString(),
                    false => null,
                };
            }

            using HttpRequestMessage linksRequest = new(
                HttpMethod.Get,
                "https://discord.com/api/v10/users/@me/connections"
            );
            linksRequest.Headers.Authorization = new("Bearer", accessToken);
            using HttpResponseMessage linksResponse = await client.SendAsync(linksRequest, ct);
            if (linksResponse.IsSuccessStatusCode)
            {
                using JsonDocument links = JsonDocument.Parse(
                    await linksResponse.Content.ReadAsStreamAsync(ct)
                );
                foreach (JsonElement link in links.RootElement.EnumerateArray())
                    if (
                        link.TryGetProperty("type", out JsonElement type)
                        && type.GetString() == "twitch"
                        && link.TryGetProperty("id", out JsonElement linkId)
                        && linkId.GetString() is { Length: > 0 } twitchId
                    )
                        linkedTwitchIds.Add(twitchId);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read the Discord installer's linked accounts");
        }

        return (installerId, linkedTwitchIds);
    }

    /// <summary>
    /// Routes a callback failure: when a desktop loopback <c>redirect_uri</c> was supplied (already vetted by
    /// <see cref="ClientRedirectPolicy"/> at start), bounce there with <c>?error=&lt;reason&gt;</c> so the
    /// loopback listener completes (failure path); otherwise (the browser) land on the dashboard's Discord page with
    /// <c>?discord_error=&lt;reason&gt;</c>, which says in words what went wrong and what to do. This callback is
    /// a full-page visit, so a JSON error body would be shown to the person as raw text.
    /// </summary>
    private IActionResult FailureResult(string? loopbackRedirect, string reason)
    {
        string encoded = Uri.EscapeDataString(reason);
        if (!string.IsNullOrWhiteSpace(loopbackRedirect))
            return Redirect(AppendQuery(loopbackRedirect, $"error={encoded}"));

        // Through the relay: a popup tells the dashboard and closes; with no opener the relay continues to the
        // Discord page, which says in words what went wrong.
        string baseUrl = Request.ResolvePublicOrigin(_config);
        string back = Uri.EscapeDataString($"{DiscordPagePath}?discord_error={encoded}");
        return Redirect($"{baseUrl}/oauth-relay?discord_error={encoded}&return={back}");
    }

    /// <summary>Appends <paramref name="query"/> to <paramref name="url"/>, choosing <c>?</c> or <c>&amp;</c>.</summary>
    private static string AppendQuery(string url, string query) =>
        url + (url.Contains('?') ? '&' : '?') + query;
}
