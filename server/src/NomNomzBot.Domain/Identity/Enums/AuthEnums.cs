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

namespace NomNomzBot.Domain.Identity.Enums;

/// <summary>
/// Canonical string constants for the identity-auth [VC:enum] columns (identity-auth §1). Stored as the
/// schema's <c>string</c> values, not CLR enums, so the DB carries the readable token and the set is the
/// single source of truth for every producer/consumer. Grouped by the column they constrain.
/// </summary>
public static class AuthEnums
{
    /// <summary>Identity platform — <c>Users.Platform</c> / <c>Channel</c> / <c>BotAccount.Platform</c>.</summary>
    public static class Platform
    {
        public const string Twitch = "twitch";
        public const string Kick = "kick";
        public const string YouTube = "youtube";
    }

    /// <summary>
    /// Login-provider keys (platform-identity §10) — the streaming <see cref="Platform"/> set PLUS login-only
    /// providers (Twitter/X, which you sign in with but never stream on). Ranges over
    /// <c>UserIdentity.Provider</c> and <c>LoginProviderDescriptor.Key</c>; <c>Channel.Provider</c> stays the
    /// narrower streaming <see cref="Platform"/> set.
    /// </summary>
    public static class LoginProvider
    {
        public const string Twitch = Platform.Twitch;
        public const string Kick = Platform.Kick;
        public const string YouTube = Platform.YouTube;

        /// <summary>Login-only — a Twitter identity never owns a <c>Channel</c> (platform-identity §10.1).</summary>
        public const string Twitter = "twitter";
    }

    /// <summary><c>Channel.Status</c> lifecycle.</summary>
    public static class ChannelStatus
    {
        public const string Active = "active";
        public const string Suspended = "suspended";
        public const string Churned = "churned";
        public const string PlatformBanned = "platform_banned";
    }

    /// <summary><c>Channel.DeploymentMode</c>.</summary>
    public static class DeploymentMode
    {
        public const string Saas = "saas";
        public const string SelfHostLite = "self_host_lite";
        public const string SelfHostFull = "self_host_full";
    }

    /// <summary><c>AuthSession.ClientType</c> — the device class a session was opened from.</summary>
    public static class ClientType
    {
        public const string Web = "web";
        public const string Desktop = "desktop";
        public const string Mobile = "mobile";
        public const string IpcDev = "ipc_dev";
    }

    /// <summary><c>RefreshToken.RevokedReason</c>.</summary>
    public static class RefreshTokenRevokedReason
    {
        public const string Logout = "logout";
        public const string Rotation = "rotation";
        public const string ReuseDetected = "reuse_detected";
        public const string Erasure = "erasure";
        public const string Admin = "admin";
    }

    /// <summary><c>IntegrationConnection.Provider</c> — the full provider surface (identity-auth §1).</summary>
    public static class IntegrationProvider
    {
        public const string Twitch = "twitch";
        public const string Spotify = "spotify";
        public const string Discord = "discord";
        public const string YouTube = "youtube";
        public const string Kick = Platform.Kick;

        /// <summary>
        /// The streamer's own bot on Kick (mirrors <c>twitch_bot</c>): a separate Kick account that chats
        /// under its own name in the streamer's channel. Only chat uses it. Without one, the streamer's
        /// <see cref="BotChoice"/> decides who speaks; no account ever takes its place.
        /// </summary>
        public const string KickBot = Platform.Kick + "_bot";
        public const string Patreon = "patreon";
        public const string Shopify = "shopify";
        public const string Treatstream = "treatstream";
        public const string AzureTts = "azure_tts";
        public const string ElevenLabs = "elevenlabs";
        public const string Marketplace = "marketplace";

        /// <summary>
        /// The channel owner's own Twitch web session token, for the chat extras only Twitch's web API has.
        /// A whole-account secret the owner opts in to; only the web-API gateway reads it.
        /// </summary>
        public const string TwitchWeb = "twitch_web";
    }

    /// <summary><c>IntegrationConnection.Status</c>.</summary>
    public static class IntegrationStatus
    {
        public const string Connected = "connected";
        public const string Expired = "expired";
        public const string Revoked = "revoked";
        public const string NeedsReauth = "needs_reauth";
        public const string Pending = "pending";

        /// <summary>The stored token cannot be decrypted (key rotated or shredded); no retry can open it.</summary>
        public const string DecryptFailed = "decrypt_failed";

        /// <summary>Only a fresh grant clears this status: routine refreshes skip it and the streamer must reconnect.</summary>
        public static bool RequiresReconnect(string status) =>
            status is NeedsReauth or DecryptFailed;
    }

    /// <summary><c>IntegrationToken.TokenType</c>.</summary>
    public static class TokenType
    {
        public const string Access = "access";
        public const string Refresh = "refresh";
        public const string App = "app";
    }

    /// <summary><c>BotAccount.IdentityType</c> — one shared platform bot, optional per-channel custom.</summary>
    public static class BotIdentityType
    {
        public const string Shared = "shared";
        public const string Custom = "custom";
    }

    /// <summary><c>User.ArrivalIntent</c>: what a person came to do. It gives no right.</summary>
    public static class ArrivalIntent
    {
        public const string Stream = "stream";
        public const string Moderate = "moderate";
        public const string Watch = "watch";

        public static bool IsKnown(string? intent) => intent is Stream or Moderate or Watch;
    }

    /// <summary><c>PlatformConnection.State</c>: who brought this platform in.</summary>
    public static class PlatformConnectionState
    {
        /// <summary>The streamer connected it.</summary>
        public const string Connected = "connected";

        /// <summary>A moderator opened it; the streamer never signed in with it.</summary>
        public const string OpenedByModerator = "opened_by_moderator";
    }

    /// <summary><c>Channel.BotChoice</c>: who the streamer chose to speak in chat.</summary>
    public static class BotChoice
    {
        public const string Own = "own";
        public const string Shared = "shared";

        /// <summary>No bot account: every line goes out under the streamer's own name.</summary>
        public const string Streamer = "streamer";
    }
}
