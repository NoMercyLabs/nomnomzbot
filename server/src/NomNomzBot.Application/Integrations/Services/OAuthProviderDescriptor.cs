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

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// The single place a provider's OAuth specifics live (integrations-oauth §3.2). Adding a provider = adding
/// one descriptor; the connect flow (<c>IIntegrationOAuthService</c>) is generic over it. Scope sets
/// enumerate the FULL manageable surface (external-API-coverage rule); a feature requests only the subset
/// it needs. The client_id/secret are resolved per request from <c>ISystemCredentialsProvider</c> (vaulted
/// store → config), so the descriptor only carries the deployment BYOK flag.
/// A shop-scoped provider (Shopify) marks <paramref name="RequiresShopDomain"/> and templates its endpoints
/// with <c>{shop}</c> — the sanitized shop name from the connect request substitutes in. A provider whose
/// identity endpoint takes the token in a custom header (Shopify's <c>X-Shopify-Access-Token</c>) names it
/// in <paramref name="IdentityTokenHeader"/>; null = standard <c>Authorization: Bearer</c>. A provider with
/// NO identity endpoint at all (TreatStream) leaves <paramref name="AccountIdentityEndpoint"/> null — the
/// connect stores the connection without an account identity rather than probing a nonexistent route.
/// A bot-account variant of an existing provider (e.g. <c>kick_bot</c>) persists under its OWN provider key
/// (never overwriting the streamer's own connection row) but authorizes through the SAME OAuth app as its
/// parent — <paramref name="CredentialsProvider"/> names that parent's key so credential resolution
/// (<c>IChannelCredentialsResolver</c> / <c>ISystemCredentialsProvider</c>) reads the shared
/// <c>{Provider}:ClientId/ClientSecret</c> config instead of a nonexistent <c>{Provider}_bot:*</c> one; null
/// means "resolve credentials under my own provider key" (every ordinary provider).
/// A provider people also sign in with (Kick) sets <paramref name="ReturnsToSignIn"/>: login, channel and bot
/// account then share one redirect address, the sign-in callback, and the state tells them apart.
/// </summary>
public sealed record OAuthProviderDescriptor(
    string Provider,
    string AuthorizeEndpoint,
    string TokenEndpoint,
    string? RevokeEndpoint,
    string? AccountIdentityEndpoint,
    bool UsesPkce,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ScopeSets,
    bool IsByok,
    bool RequiresShopDomain = false,
    string? IdentityTokenHeader = null,
    string? CredentialsProvider = null,
    bool ReturnsToSignIn = false
);
