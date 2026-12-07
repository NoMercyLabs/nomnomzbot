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

using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// The registry of OAuth provider descriptors (integrations-oauth §3.2). Holds the Spotify + YouTube
/// descriptors (endpoints + the full manageable scope-set surface) and resolves credentials per deployment:
/// SaaS uses the platform app credentials from config; a self-host operator's own
/// <c>{Provider}:ClientId/ClientSecret</c> is BYOK. A new ordinary OAuth2 provider plugs in as one more
/// descriptor here — no new controller or service.
/// </summary>
public sealed class OAuthProviderRegistry : IOAuthProviderRegistry
{
    private readonly IConfiguration _configuration;

    public OAuthProviderRegistry(IConfiguration configuration) => _configuration = configuration;

    public IReadOnlyList<string> KnownProviders { get; } =
    [
        AuthEnums.IntegrationProvider.Spotify,
        AuthEnums.IntegrationProvider.YouTube,
        AuthEnums.IntegrationProvider.Kick,
        AuthEnums.IntegrationProvider.KickBot,
        AuthEnums.IntegrationProvider.Patreon,
        AuthEnums.IntegrationProvider.Shopify,
        AuthEnums.IntegrationProvider.Treatstream,
    ];

    public Result<OAuthProviderDescriptor> Resolve(string provider, Guid broadcasterId)
    {
        string key = provider.ToLowerInvariant();
        return key switch
        {
            AuthEnums.IntegrationProvider.Spotify => Result.Success(Spotify()),
            AuthEnums.IntegrationProvider.YouTube => Result.Success(YouTube()),
            AuthEnums.IntegrationProvider.Kick => Result.Success(Kick()),
            AuthEnums.IntegrationProvider.KickBot => Result.Success(KickBot()),
            AuthEnums.IntegrationProvider.Patreon => Result.Success(Patreon()),
            AuthEnums.IntegrationProvider.Shopify => Result.Success(Shopify()),
            AuthEnums.IntegrationProvider.Treatstream => Result.Success(Treatstream()),
            _ => Result.Failure<OAuthProviderDescriptor>(
                $"Unknown OAuth provider '{provider}'.",
                "UNKNOWN_PROVIDER"
            ),
        };
    }

    private OAuthProviderDescriptor Spotify() =>
        new(
            Provider: AuthEnums.IntegrationProvider.Spotify,
            AuthorizeEndpoint: "https://accounts.spotify.com/authorize",
            TokenEndpoint: "https://accounts.spotify.com/api/token",
            RevokeEndpoint: null, // Spotify has no token-revocation endpoint.
            AccountIdentityEndpoint: "https://api.spotify.com/v1/me",
            UsesPkce: true,
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                ["spotify.playback"] =
                [
                    "user-read-playback-state",
                    "user-modify-playback-state",
                    "user-read-currently-playing",
                    // Search and track lookup send market=from_token; Spotify refuses that without this scope.
                    "user-read-private",
                ],
                ["spotify.library"] =
                [
                    "playlist-read-private",
                    "playlist-modify-public",
                    "playlist-modify-private",
                    "user-library-read",
                    "user-library-modify",
                ],
                // Progressive: only requested when the streamer enables the OBS playback widget's embedded
                // audio, since it lets the SDK become a real Connect device and stream — a materially
                // bigger consent than read/control. streaming + user-read-email/private are Spotify's own
                // documented Web Playback SDK requirements.
                ["spotify.streaming"] = ["streaming", "user-read-email", "user-read-private"],
            },
            IsByok: ResolveIsByok("Spotify")
        );

    private OAuthProviderDescriptor Kick() =>
        new(
            Provider: AuthEnums.IntegrationProvider.Kick,
            AuthorizeEndpoint: "https://id.kick.com/oauth/authorize",
            TokenEndpoint: "https://id.kick.com/oauth/token",
            RevokeEndpoint: "https://id.kick.com/oauth/revoke",
            AccountIdentityEndpoint: "https://api.kick.com/public/v1/users",
            UsesPkce: true,
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                // The streamer-plane grant the Kick chat platform needs (slice 3b-2c; live docs
                // 2026-07-11): send + moderation + the webhook event subscription the chat READ rides.
                ["kick.chat"] =
                [
                    "user:read",
                    "chat:write",
                    "moderation:ban",
                    "moderation:chat_message:manage",
                    "events:subscribe",
                ],
            },
            IsByok: ResolveIsByok("Kick"),
            ReturnsToSignIn: true
        );

    // A channel's dedicated Kick bot account (mirrors twitch_bot's ChannelBotController): the SAME Kick OAuth
    // app + endpoints as the streamer's own connect (CredentialsProvider="kick" — there is no separate
    // KICK_BOT_CLIENT_ID/SECRET, only a distinct authorizing Kick account and a distinct persisted provider
    // key, kick_bot, so KickAccessTokenProvider.IsBotAccount resolves it before falling back to the
    // streamer's own kick connection). The chat scopes match kick.chat exactly — the bot needs the identical
    // send + moderation + event-subscription grant, just under its own account.
    private OAuthProviderDescriptor KickBot() =>
        new(
            Provider: AuthEnums.IntegrationProvider.KickBot,
            AuthorizeEndpoint: "https://id.kick.com/oauth/authorize",
            TokenEndpoint: "https://id.kick.com/oauth/token",
            RevokeEndpoint: "https://id.kick.com/oauth/revoke",
            AccountIdentityEndpoint: "https://api.kick.com/public/v1/users",
            UsesPkce: true,
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                ["kick_bot.chat"] =
                [
                    "user:read",
                    "chat:write",
                    "moderation:ban",
                    "moderation:chat_message:manage",
                    "events:subscribe",
                ],
            },
            IsByok: ResolveIsByok("Kick"),
            CredentialsProvider: AuthEnums.IntegrationProvider.Kick,
            ReturnsToSignIn: true
        );

    private OAuthProviderDescriptor Patreon() =>
        new(
            Provider: AuthEnums.IntegrationProvider.Patreon,
            AuthorizeEndpoint: "https://www.patreon.com/oauth2/authorize",
            TokenEndpoint: "https://www.patreon.com/api/oauth2/token",
            RevokeEndpoint: null, // Patreon documents no token-revocation endpoint.
            AccountIdentityEndpoint: "https://www.patreon.com/api/oauth2/v2/identity",
            UsesPkce: false, // confidential client (client secret); Patreon documents no PKCE support.
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                // The supporter-events ingest core (supporter-events.md): who the creator is, their
                // campaign, its members, and webhook management — w:campaigns.webhook lets the bot
                // register the members/pledge webhooks itself instead of a manual portal trip.
                ["patreon.supporters"] =
                [
                    "identity",
                    "campaigns",
                    "campaigns.members",
                    "w:campaigns.webhook",
                ],
                // Member PII (emails/addresses) is its own opt-in set — never bundled into the core grant.
                ["patreon.members_pii"] = ["campaigns.members[email]", "campaigns.members.address"],
                ["patreon.posts"] = ["campaigns.posts"],
                ["patreon.lives"] = ["campaigns.lives", "w:campaigns.lives"],
            },
            IsByok: ResolveIsByok("Patreon")
        );

    private OAuthProviderDescriptor Shopify() =>
        new(
            Provider: AuthEnums.IntegrationProvider.Shopify,
            // Shop-scoped endpoints (shopify.dev authorization-code-grant): {shop} substitutes the
            // sanitized shop name from the connect request.
            AuthorizeEndpoint: "https://{shop}.myshopify.com/admin/oauth/authorize",
            TokenEndpoint: "https://{shop}.myshopify.com/admin/oauth/access_token",
            RevokeEndpoint: null,
            AccountIdentityEndpoint: "https://{shop}.myshopify.com/admin/api/2025-10/shop.json",
            UsesPkce: false, // confidential client; Shopify's grant has no PKCE.
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                // The supporter-events merch ingest core: read orders + manage the orders webhooks the
                // bot registers itself.
                ["shopify.orders"] = ["read_orders"],
            },
            IsByok: ResolveIsByok("Shopify"),
            RequiresShopDomain: true,
            IdentityTokenHeader: "X-Shopify-Access-Token"
        );

    private OAuthProviderDescriptor Treatstream() =>
        new(
            Provider: AuthEnums.IntegrationProvider.Treatstream,
            // Verified against treatstream.com/api/details: a confidential client, no PKCE, and NO
            // identity endpoint — the connect stores the connection identity-less.
            AuthorizeEndpoint: "https://treatstream.com/Oauth2/Authorize",
            TokenEndpoint: "https://treatstream.com/Oauth2/Authorize/token",
            RevokeEndpoint: null,
            AccountIdentityEndpoint: null,
            UsesPkce: false,
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                // TreatStream's whole API surface rides one scope; the socket token for realtime treats
                // is exchanged from the access token (supporter-events.md D3).
                ["treatstream.treats"] = ["userinfo"],
            },
            IsByok: ResolveIsByok("Treatstream")
        );

    private OAuthProviderDescriptor YouTube() =>
        new(
            Provider: AuthEnums.IntegrationProvider.YouTube,
            AuthorizeEndpoint: "https://accounts.google.com/o/oauth2/v2/auth",
            TokenEndpoint: "https://oauth2.googleapis.com/token",
            RevokeEndpoint: "https://oauth2.googleapis.com/revoke",
            AccountIdentityEndpoint: "https://www.googleapis.com/oauth2/v3/userinfo",
            UsesPkce: true,
            ScopeSets: new Dictionary<string, IReadOnlyList<string>>
            {
                // youtube.force-ssl is required by the Live Chat moderation endpoints (messages.insert,
                // bans.insert/delete, messages.delete) alongside the broad "youtube" scope — bundled into
                // the manage set so every write (reply/ban/delete) actually authorizes. A connection granted
                // under the old (force-ssl-less) list no longer counts as having "youtube.manage" granted
                // (GrantedScopeSets requires ALL scopes present), which surfaces the existing additive
                // re-grant prompt rather than forcing a logout (progressive scopes).
                ["youtube.manage"] =
                [
                    "https://www.googleapis.com/auth/youtube",
                    "https://www.googleapis.com/auth/youtube.force-ssl",
                ],
                ["youtube.readonly"] = ["https://www.googleapis.com/auth/youtube.readonly"],
                // Asked for on their own, after the connect: a connected channel keeps its grant and adds
                // these. members.list and membershipsLevels.list accept only the memberships scope; the
                // monetary analytics scope covers the views and the revenue reports of reports.query.
                ["youtube.members"] =
                [
                    "https://www.googleapis.com/auth/youtube.channel-memberships.creator",
                ],
                // reports.query says (live docs, 2026-11-10) that requests "now require access to" the
                // youtube.readonly scope, besides an analytics scope. So the analytics grant asks for both.
                ["youtube.analytics"] =
                [
                    "https://www.googleapis.com/auth/yt-analytics-monetary.readonly",
                    "https://www.googleapis.com/auth/youtube.readonly",
                ],
            },
            IsByok: ResolveIsByok("YouTube")
        );

    /// <summary>
    /// The deployment BYOK flag: a self-host operator's own <c>{Provider}:Byok</c> marks bring-your-own-key.
    /// The client_id/secret themselves are resolved per request by <c>ISystemCredentialsProvider</c> (vaulted
    /// store → config); per-tenant BYOK overrides ride <c>IntegrationConnection.IsByok</c> at connect time.
    /// </summary>
    private bool ResolveIsByok(string configSection) =>
        !string.IsNullOrWhiteSpace(_configuration[$"{configSection}:Byok"]);
}
