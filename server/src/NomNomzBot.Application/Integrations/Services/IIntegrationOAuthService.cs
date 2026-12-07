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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// The generic, descriptor-driven OAuth connect flow for non-Twitch providers (integrations-oauth §3.1):
/// authorize → callback → token-exchange, then hand the tokens to identity-auth's
/// <c>IIntegrationTokenVault</c> (crypto-vaulted). It owns the OAuth dance with PKCE + signed single-use
/// state and is generic over <c>OAuthProviderDescriptor</c> — a new provider is a descriptor, not new code.
/// It never stores tokens itself.
/// </summary>
public interface IIntegrationOAuthService
{
    /// <summary>
    /// Builds the authorize URL (PKCE challenge + signed state bound to broadcaster/provider/scopeSet/
    /// returnUrl) and stashes the verifier + state single-use in the cache. Fails on unknown provider,
    /// invalid scope-set, or a disallowed tier-gated connect.
    /// <para>
    /// <paramref name="publicOrigin"/> is the public <c>scheme://host</c> the request arrived on (the tunnel /
    /// domain the dashboard was served from, resolved by the API layer) — the <c>redirect_uri</c> is built from
    /// it and persisted in the state so the callback's token exchange reuses the exact same value (OAuth requires
    /// a byte-for-byte match). Spotify rejects loopback callbacks, so this must be the https public origin.
    /// </para>
    /// <para>
    /// <paramref name="shopDomain"/> is the shop name for a shop-scoped provider (Shopify) — required there,
    /// ignored elsewhere. Accepts the bare name or a pasted <c>name.myshopify.com</c>; it is sanitized and
    /// persisted in the state so the callback exchanges against the same shop.
    /// </para>
    /// </summary>
    Task<Result<OAuthStartDto>> StartConnectAsync(
        Guid broadcasterId,
        string provider,
        string scopeSetKey,
        string? returnUrl,
        Guid actingUserId,
        string publicOrigin,
        string? shopDomain = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The provider key of the connect that waits for <paramref name="state"/>, or null when the state belongs
    /// to no connect (a plain sign-in, or expired). Reads only; the callback consumes the state.
    /// </summary>
    Task<string?> PendingProviderAsync(
        string? state,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Handles the callback: validates+consumes state, exchanges code (+PKCE verifier) for tokens, reads the
    /// provider account identity, then persists via <c>IIntegrationTokenVault</c> (upsert + vault) and
    /// reconciles granted vs requested scopes. Fail-closed on state/PKCE/exchange failure (no partial
    /// connection persisted). The token exchange's <c>redirect_uri</c> is the one persisted at connect-start, so
    /// it matches the authorize request exactly regardless of the callback request's host.
    /// <para>
    /// <paramref name="publicOrigin"/> is the public <c>scheme://host</c> the callback request arrived on
    /// (resolved by the API layer, same as <see cref="StartConnectAsync"/>) — it is the fallback
    /// <see cref="OAuthCallbackResultDto.RedirectTarget"/> when the connect-start carried no
    /// <c>returnUrl</c>. When omitted, falls back to the configured (possibly loopback) <c>App:BaseUrl</c>.
    /// </para>
    /// </summary>
    Task<Result<OAuthCallbackResultDto>> HandleCallbackAsync(
        string provider,
        OAuthCallbackParams callbackParams,
        string? publicOrigin = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Revokes the provider token where supported, then disconnects via the vault (soft-delete). Idempotent.
    /// </summary>
    Task<Result> DisconnectAsync(
        Guid broadcasterId,
        string provider,
        Guid actingUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>The integrations-screen read model: per provider, connected?, account, granted scope-sets, capabilities.</summary>
    Task<Result<IReadOnlyList<IntegrationStatusDto>>> GetStatusAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
