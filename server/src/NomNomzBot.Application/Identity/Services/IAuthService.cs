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
using NomNomzBot.Application.Identity.Dtos;

namespace NomNomzBot.Application.Identity.Services;

/// <summary>
/// Twitch identity/login + bot OAuth (identity-auth §3.1). Ids are <see cref="Guid"/>; the callback is
/// session-aware (opens an <c>AuthSession</c> + issues a rotating refresh token via <c>ISessionService</c>)
/// and vaults Twitch tokens via <c>IIntegrationTokenVault</c>. Twitch is the identity/login provider; the
/// generic non-Twitch connect lives in <c>IIntegrationOAuthService</c>.
/// </summary>
public interface IAuthService
{
    // ── User OAuth ──────────────────────────────────────────────────────────

    /// <summary>
    /// Builds the Twitch login authorize URL, resolving the platform's Twitch client id from the
    /// configured app credentials (DB-vaulted first, then config). Fails <c>TWITCH_NOT_CONFIGURED</c> when no
    /// credentials are set yet — so the dashboard tells the operator to finish setup instead of starting a
    /// broken OAuth flow. When <paramref name="broadcasterHint"/> resolves to an existing channel, the
    /// requested scope set widens to <c>base ∪ currently-granted ∪ recorded-missing</c> (identity-auth §3.4a):
    /// a returning operator's redirect re-auth is then ADDITIVE — it clears every recorded gap (even a
    /// runtime-detected scope outside the base set) and never silently drops an extra scope the connection
    /// already holds. A fresh login (no hint) requests the standard base set. A viewer or moderator start asks
    /// the scopes of <paramref name="role"/> (see <c>TwitchLoginScopes</c>) and, when <paramref name="userHint"/>
    /// names the signed-in person, ALSO the scopes that person's own personal Twitch connection already holds,
    /// so signing in again never narrows what they granted before. A channel connection is never read for this:
    /// a channel owner's grant is far larger than a viewer or moderator sign-in may ask.
    /// </summary>
    Task<Result<string>> GetTwitchOAuthUrl(
        TwitchLoginRole role,
        string? state = null,
        string? baseUrl = null,
        Guid? broadcasterHint = null,
        CancellationToken cancellationToken = default,
        Guid? userHint = null
    );

    Task<Result<AuthResultDto>> HandleTwitchCallbackAsync(
        OAuthCallbackDto callback,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Viewer callback: writes the viewer's User row and opens a session. The session is bound to no channel,
    /// except when the sign-in started from a live session of the SAME person on a channel
    /// (<paramref name="arrivingUserId"/> equals the Twitch account that signed in): then it keeps that
    /// <paramref name="arrivingChannelId"/>. A session of another person never lends its channel.
    /// With <see cref="TwitchLoginRole.Person"/> it stores no token, and the owner of an onboarded Twitch
    /// channel gets a session on that channel.
    /// </summary>
    Task<Result<AuthResultDto>> HandleTwitchViewerCallbackAsync(
        OAuthCallbackDto callback,
        AuthContextDto context,
        CancellationToken cancellationToken = default,
        Guid? arrivingUserId = null,
        Guid? arrivingChannelId = null,
        TwitchLoginRole role = TwitchLoginRole.Viewer
    );

    /// <summary>
    /// Proves which Twitch account came back with the code. It writes no user, opens no session and stores no
    /// token.
    /// </summary>
    Task<Result<ExternalIdentityProof>> ProveTwitchIdentityAsync(
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    );

    // ── Device Code Flow login (no client secret) ────────────────────────────
    // NomNomzBot ships its own public client id, so the streamer logs in by approving a short user code at
    // twitch.tv/activate — no Twitch app registration. Start mints the code; the client polls until the
    // operator approves (or it expires). On approval the streamer poll opens a session exactly like the
    // callback path; the bot poll vaults the shared-bot tokens.

    /// <summary>Begin a device login: mint a user/device code for the login scopes of <paramref name="role"/>.</summary>
    Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginAsync(
        CancellationToken cancellationToken = default,
        TwitchLoginRole role = TwitchLoginRole.Broadcaster
    );

    /// <summary>
    /// Begin a streamer device login requesting an explicit scope set — the additive scope re-grant (identity-auth
    /// §3.4a). The caller passes <c>granted ∪ missing</c> so the existing grant is preserved and only the delta is
    /// new to the operator; polling reuses the normal streamer device poll, which reconciles the widened grant onto
    /// the existing connection and clears the resolved gaps. Distinct from the base login start, which is fixed to
    /// the standard login scopes.
    /// </summary>
    Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginForScopesAsync(
        IReadOnlyList<string> scopes,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Poll a device login once. On <c>authorized</c> a session is opened and the result carries the auth
    /// tokens; otherwise just the poll status. A broadcaster login vaults the tokens and upserts the channel;
    /// every other <paramref name="role"/> does what its browser callback does.
    /// </summary>
    Task<Result<DeviceLoginPollDto>> PollTwitchDeviceLoginAsync(
        string deviceCode,
        AuthContextDto context,
        CancellationToken cancellationToken = default,
        TwitchLoginRole role = TwitchLoginRole.Broadcaster
    );

    /// <summary>Begin a bot-account device login: mint a user/device code for the bot chat scopes.</summary>
    Task<Result<DeviceCodeStartDto>> StartBotDeviceLoginAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Begin a bot device login for ONE channel's own bot: the same code as
    /// <see cref="StartBotDeviceLoginAsync"/>, minted only when the channel's plan includes its own bot. Fails
    /// <c>NOT_ENTITLED</c> otherwise, before Twitch is asked for a code. Complete it with
    /// <see cref="PollChannelBotDeviceLoginAsync"/>.
    /// </summary>
    Task<Result<DeviceCodeStartDto>> StartChannelBotDeviceLoginAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Poll a bot device login once. On <c>authorized</c> the SHARED platform bot is connected + vaulted.
    /// This is the platform-wide identity every channel without its own bot speaks through — connecting it
    /// replaces the bot for the whole deployment, so it refuses a takeover when one is already established.
    /// A single channel wanting its own bot must use <see cref="PollChannelBotDeviceLoginAsync"/> instead.
    /// </summary>
    Task<Result<DeviceBotPollDto>> PollBotDeviceLoginAsync(
        string deviceCode,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Poll a bot device login once for ONE channel. On <c>authorized</c> a per-channel custom bot
    /// (<c>IdentityType=custom</c>) is connected, vaulted against that broadcaster, and authorized for it —
    /// leaving the shared platform bot untouched.
    /// <para>
    /// This exists because the dashboard's channel Integrations page previously had only the shared flow to
    /// call, so a channel connecting "its bot" silently took over the platform bot for every other channel.
    /// The device code itself is minted by <see cref="StartBotDeviceLoginAsync"/> — same scopes, same user
    /// approval; only the establishment differs.
    /// </para>
    /// </summary>
    Task<Result<DeviceBotPollDto>> PollChannelBotDeviceLoginAsync(
        Guid broadcasterId,
        string deviceCode,
        CancellationToken cancellationToken = default
    );

    Task<Result<AuthResultDto>> RefreshTokenAsync(
        string refreshToken,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    );

    Task<Result> LogoutAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default
    );

    Task<Result<int>> LogoutAllAsync(Guid userId, CancellationToken cancellationToken = default);

    // ── Platform bot (NomNomzBot) — IsPlatformPrincipal gate, BroadcasterId=null ──

    /// <summary>
    /// Builds the bot-account authorize URL. Fails <c>TWITCH_NOT_CONFIGURED</c> until the Twitch app
    /// credentials are configured (the wizard's first step), so the bot step can't run before its prerequisite.
    /// </summary>
    Task<Result<string>> GetTwitchBotOAuthUrl(
        string? state = null,
        string? baseUrl = null,
        CancellationToken cancellationToken = default
    );

    Task<Result<BotStatusDto>> HandleTwitchBotCallbackAsync(
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    );

    Task<Result<BotStatusDto>> GetBotStatusAsync(CancellationToken cancellationToken = default);

    Task<Result> DisconnectBotAsync(CancellationToken cancellationToken = default);

    // ── Custom (white-label) bot — per-channel, BroadcasterId=channelId ──

    /// <summary>
    /// Builds the per-channel custom-bot authorize URL. Fails <c>TWITCH_NOT_CONFIGURED</c> until the Twitch
    /// app credentials are configured.
    /// </summary>
    Task<Result<string>> GetTwitchChannelBotOAuthUrl(
        Guid broadcasterId,
        string? state = null,
        string? baseUrl = null,
        CancellationToken cancellationToken = default
    );

    Task<Result<BotStatusDto>> HandleTwitchChannelBotCallbackAsync(
        Guid broadcasterId,
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    );

    Task<Result<BotStatusDto>> GetChannelBotStatusAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Ends every bot of the channel's own and forgets who speaks: nobody does until the streamer chooses
    /// again.
    /// </summary>
    Task<Result> DisconnectChannelBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// DTO describing the bot that speaks in a channel. <paramref name="UsesSharedBot"/> is true when that bot is
/// the platform's shared system bot rather than an account the channel registered itself.
/// </summary>
public record BotStatusDto(
    bool Connected,
    string? Login,
    string? DisplayName,
    string? ProfileImageUrl,
    bool UsesSharedBot = false
);
