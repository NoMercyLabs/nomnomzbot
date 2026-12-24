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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Which bearer a Helix call rides on. <see cref="App"/> uses the bot token (the bot's own user token, for
/// subject-agnostic reads); <see cref="User"/> uses the broadcaster's user token (tenant-scoped reads/writes);
/// <see cref="Operator"/> uses the logged-in operator's OWN user token (resolved by <c>OperatorUserId</c>),
/// for acting AS the dashboard operator rather than the tenant broadcaster (chat-client.md §3.1);
/// <see cref="BotApp"/> uses a real <c>client_credentials</c> app access token (subject-agnostic) — the
/// badge-bearing token the chat send rides so Twitch awards the bot its chatbot badge.
/// </summary>
public enum TwitchHelixAuth
{
    App = 0,
    User = 1,
    Operator = 2,
    BotApp = 3,

    /// <summary>
    /// The broadcaster's OWN user token, with no bot-token fallback — the call fails with <c>no_token</c>
    /// when this tenant has not granted one. Use wherever Twitch checks the token's identity against the
    /// subject rather than only its scopes; <see cref="User"/> may silently sign the call as the bot.
    /// </summary>
    UserStrict = 4,

    /// <summary>
    /// The token of the tenant's OWN white-label bot (its active custom bot authorization), resolved by
    /// <c>BroadcasterId</c>. No fallback: the call fails with <c>no_token</c> when the tenant has no own bot.
    /// </summary>
    ChannelBot = 5,
}

/// <summary>
/// One DTO-agnostic Helix request: HTTP method, the path under <c>/helix</c>, the query, an optional
/// JSON body, the auth kind, and the call priority. The per-endpoint (codegen-fed) methods build one of
/// these and hand it to <see cref="ITwitchHelixTransport"/> — the request shape is the only coupling
/// between the hand-written methods and the shared pipeline.
/// </summary>
/// <param name="Method">HTTP verb (GET / POST / PATCH / DELETE).</param>
/// <param name="Path">Path under the Helix base, no leading slash (e.g. <c>users</c>, <c>moderation/bans</c>).</param>
/// <param name="Auth">App/bot token vs broadcaster user token.</param>
/// <param name="BroadcasterId">Tenant whose user token is used and whose Twitch id resolves the request; null for app-token calls.</param>
/// <param name="Query">Query parameters appended to the URL (values URL-encoded by the transport).</param>
/// <param name="Body">Optional object serialised as the JSON request body; null for bodyless calls.</param>
/// <param name="Priority">Two-band rate-limiter priority; user-triggered calls jump background polls.</param>
/// <param name="OperatorUserId">The operator whose OWN token signs the call when <c>Auth</c> is <see cref="TwitchHelixAuth.Operator"/>; null otherwise.</param>
/// <param name="OperatorScope">The Twitch permission an <see cref="TwitchHelixAuth.Operator"/> call needs; it picks which of the operator's own connections signs. Required with <c>OperatorUserId</c>.</param>
public sealed record TwitchHelixRequest(
    HttpMethod Method,
    string Path,
    TwitchHelixAuth Auth,
    Guid? BroadcasterId = null,
    IReadOnlyList<KeyValuePair<string, string>>? Query = null,
    object? Body = null,
    TwitchCallPriority Priority = TwitchCallPriority.Background,
    Guid? OperatorUserId = null,
    string? OperatorScope = null
);
