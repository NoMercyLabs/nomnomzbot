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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Resolves a usable, decrypted Helix bearer token for a call (twitch-helix.md §3.5), choosing
/// the bot/app token or the broadcaster's user token, and exposes scope state for pre-checks.
/// The hard invariant: the resolver yields a Twitch <c>string</c> identity for the limiter and
/// the bearer — Twitch never receives a tenant <see cref="Guid"/>.
/// </summary>
public interface ITwitchTokenResolver
{
    /// <summary>
    /// Returns the bot account token (service <c>twitch_bot</c>, no broadcaster). Used for
    /// read endpoints whose subject is not a specific tenant. Fails with <c>no_token</c> when absent.
    /// </summary>
    Task<Result<TwitchAccessContext>> GetBotTokenAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the platform's app access token (<c>client_credentials</c>, service <c>twitch_app</c>, no
    /// broadcaster) — the subject-agnostic, badge-bearing token the chat send rides so the bot gets its
    /// chatbot badge. Minted and cached by <see cref="ITwitchAppTokenProvider"/>; on a 401 the transport
    /// calls <see cref="RefreshAsync"/>, which re-mints (an app token is not refreshable). Fails with
    /// <c>no_token</c> when the platform app secret is not configured.
    /// </summary>
    Task<Result<TwitchAccessContext>> GetAppTokenAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the broadcaster's user token (service <c>twitch</c>) for tenant <paramref name="broadcasterId"/>,
    /// falling back to the bot token when no user token exists. Fails with <c>no_token</c> when neither is present.
    /// </summary>
    /// <param name="allowBotFallback">
    /// <c>true</c> (default) keeps the read-scope convenience: a tenant with no grant of its own borrows the
    /// platform bot token, which is enough for the plain Helix GETs that only need read scopes.
    /// <c>false</c> demands a genuine grant for THIS broadcaster and fails with <c>no_token</c> otherwise.
    /// Required wherever Twitch checks the token's own identity against the subject rather than just its
    /// scopes — above all EventSub creates and deletes, where borrowing the bot token both fails the call
    /// ("subscription missing proper authorization") and silently binds the tenant's websocket to the bot
    /// user, exhausting its 3-transport cap.
    /// </param>
    Task<Result<TwitchAccessContext>> GetBroadcasterTokenAsync(
        Guid broadcasterId,
        bool allowBotFallback = true,
        CancellationToken ct = default
    );

    /// <summary>
    /// Returns the token of channel <paramref name="broadcasterId"/>'s own white-label bot: the connection behind
    /// its active custom Twitch bot authorization (service <c>twitch_bot</c>, this broadcaster). It never falls
    /// back to the shared bot or the owner. Fails with <c>no_token</c> when the channel has no active own bot.
    /// </summary>
    Task<Result<TwitchAccessContext>> GetChannelBotTokenAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Returns the logged-in operator's OWN Twitch user token (service <c>twitch</c>) — the connection whose
    /// Twitch account IS this user, independent of which tenant it is filed under (chat-client.md §3.1). Used to
    /// send/act AS the operator (a moderator in a channel they moderate), not the tenant broadcaster. A user can
    /// have two connections; the one that holds <paramref name="scope"/> is used. Fails with <c>no_token</c> when
    /// the user has no Twitch identity, and with <c>missing_scope</c> plus <see cref="OwnPermissionNeeded"/> when no
    /// connection holds the scope, or there is none.
    /// </summary>
    Task<Result<TwitchAccessContext>> GetUserTokenAsync(
        Guid userId,
        string scope,
        CancellationToken ct = default
    );

    /// <summary>
    /// Forces a single token refresh for the identity behind <paramref name="context"/> via the auth layer
    /// and returns the refreshed context. Called by the transport on a 401 (refresh-and-retry once).
    /// Fails when no refresh is possible (e.g. the app/bot token, or the refresh itself failed).
    /// </summary>
    Task<Result<TwitchAccessContext>> RefreshAsync(
        TwitchAccessContext context,
        CancellationToken ct = default
    );

    /// <summary>
    /// True if the connection backing the broadcaster's token has been granted <paramref name="scope"/>.
    /// Reads the granted scope set; a missing scope short-circuits a call with <c>missing_scope</c>.
    /// </summary>
    Task<bool> HasScopeAsync(Guid broadcasterId, string scope, CancellationToken ct = default);

    /// <summary>
    /// True if the user's OWN Twitch connection (the one whose Twitch account is this user, the same one
    /// <see cref="GetUserTokenAsync"/> signs with) has been granted <paramref name="scope"/>. Use this for a
    /// call made as a viewer or moderator; <see cref="HasScopeAsync"/> matches by broadcaster id and finds no
    /// personal connection. A gap is not reported as a tenant card: the user, not a channel, must re-grant.
    /// </summary>
    Task<bool> HasUserScopeAsync(Guid userId, string scope, CancellationToken ct = default);

    /// <summary>
    /// True if the connection backing the bot token (<see cref="GetBotTokenAsync"/>) has been granted
    /// <paramref name="scope"/>. A gap is reported as a missing-scope card on <paramref name="channelId"/>,
    /// the channel the bot call serves.
    /// </summary>
    Task<bool> HasBotScopeAsync(Guid channelId, string scope, CancellationToken ct = default);

    /// <summary>
    /// True if the streamer picked the shared bot for this channel. Everywhere else it signs nothing that chat
    /// can see, also when an own bot's sign-in stopped working.
    /// </summary>
    Task<bool> SharedBotSpeaksAsync(Guid channelId, CancellationToken ct = default);
}
