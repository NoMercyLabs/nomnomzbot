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

namespace NomNomzBot.Application.Contracts.Discord;

/// <summary>
/// The Discord REST adapter — the ONLY thing that talks to Discord (discord.md §3.5). Every method resolves the
/// tenant's decrypted bot token per call (the discord <c>IntegrationConnection</c> → vault), never a cached
/// plaintext token; a crypto-shredded DEK surfaces as <c>Result.Failure</c>. Never throws for a Discord-side
/// failure.
/// </summary>
public interface IDiscordBotGateway
{
    /// <summary>
    /// Posts a channel message (optionally embed + role ping) with the tenant's decrypted bot token. Returns
    /// the Discord message id; failure → <c>Result.Failure</c>.
    /// </summary>
    Task<Result<string>> PostMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOutboundMessage message,
        CancellationToken ct = default
    );

    /// <summary>
    /// Replaces the text of a message the bot posted. The embed and the button stay, and nobody is pinged again.
    /// A message that is gone answers <c>DISCORD_NOT_FOUND</c>.
    /// </summary>
    Task<Result> EditMessageAsync(
        Guid broadcasterId,
        string channelId,
        string messageId,
        string content,
        string? pingRoleId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Opens (or returns the existing) DM channel with a member — <c>POST /users/@me/channels</c> with
    /// <c>recipient_id</c> — returning the DM channel id. Messages then go through
    /// <see cref="PostMessageAsync"/> against that id. A member who blocks DMs surfaces as failure at
    /// send time (Discord 50007), not here.
    /// </summary>
    Task<Result<string>> OpenDmChannelAsync(
        Guid broadcasterId,
        string discordMemberId,
        CancellationToken ct = default
    );

    /// <summary>Posts the role self-assign button message; returns its message id.</summary>
    Task<Result<string>> PostButtonMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOptInButton button,
        CancellationToken ct = default
    );

    /// <summary>Adds a guild role on a member (opt-in enforcement).</summary>
    Task<Result> AddMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    );

    /// <summary>Removes a guild role on a member (opt-out enforcement).</summary>
    Task<Result> RemoveMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    );

    /// <summary>Reads the guild's live profile (<c>GET /guilds/{id}</c>) for the dashboard pickers.</summary>
    Task<Result<DiscordGuildInfoDto>> GetGuildAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    );

    /// <summary>Reads the guild's live role list (<c>GET /guilds/{id}/roles</c>).</summary>
    Task<Result<IReadOnlyList<DiscordGuildRoleDto>>> GetGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Finds guild members by name: <c>GET /guilds/{id}/members/search</c> for a non-empty
    /// <paramref name="query"/> (prefix of username or nickname), else the first <paramref name="limit"/> members
    /// (<c>GET /guilds/{id}/members</c>, needs the Server Members intent).
    /// </summary>
    Task<Result<IReadOnlyList<DiscordGuildMemberDto>>> SearchGuildMembersAsync(
        Guid broadcasterId,
        string guildId,
        string? query,
        int limit,
        CancellationToken ct = default
    );

    /// <summary>Reads one guild member (<c>GET /guilds/{id}/members/{user.id}</c>), to show a saved member by name.</summary>
    Task<Result<DiscordGuildMemberDto>> GetGuildMemberAsync(
        Guid broadcasterId,
        string guildId,
        string memberId,
        CancellationToken ct = default
    );

    /// <summary>Reads the guild's live channel list (<c>GET /guilds/{id}/channels</c>).</summary>
    Task<Result<IReadOnlyList<DiscordGuildChannelDto>>> GetGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Proactively checks whether the bot can grant/revoke <paramref name="roleId"/> in <paramref name="guildId"/>
    /// before attempting it — Discord's own 403 for a missing-permission call and a below-hierarchy call carry
    /// the identical wire error (code 50013), so the distinct, actionable reasons required by the live-role
    /// feature (discord.md live-role extension) can only come from checking the bot's own guild member roles
    /// and their permission bits here. Failure codes: <c>DISCORD_MISSING_MANAGE_ROLES</c> (the bot has no role
    /// granting Manage Roles in the guild) and <c>DISCORD_ROLE_HIERARCHY</c> (the bot's highest role sits at or
    /// below <paramref name="roleId"/> in the guild's role order).
    /// </summary>
    Task<Result> ValidateRoleAssignableAsync(
        Guid broadcasterId,
        string guildId,
        string roleId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Every guild role, each carrying whether the bot can assign it right now — the same hierarchy/permission
    /// check as <see cref="ValidateRoleAssignableAsync"/>, evaluated once against the bot's own role state
    /// instead of one Discord round-trip per role (S055c: turns the picker's type-only disabling into an
    /// honest, actionable one).
    /// </summary>
    Task<Result<IReadOnlyList<DiscordAssignableRoleDto>>> GetAssignableGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Every guild channel, each carrying whether the bot can post in it right now — computed from the bot's
    /// effective permissions in that channel, honoring per-channel permission overwrites (a channel-level deny
    /// can override a guild-level allow; guild permissions alone are not enough) (S055c).
    /// </summary>
    Task<Result<IReadOnlyList<DiscordPostableChannelDto>>> GetPostableGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Creates (or, per Discord's own de-dupe rule for a non-unique request, reuses) a permanent, unlimited-use
    /// invite for <paramref name="channelId"/> (<c>POST /channels/{id}/invites</c>, requires Create Instant
    /// Invite in that channel) — the real backend a <c>!discord</c> chat command needs; there is no stored
    /// invite URL anywhere in the schema to read instead. Returns the bare invite code
    /// (<c>discord.gg/{code}</c>), not a fabricated link.
    /// </summary>
    Task<Result<string>> CreateChannelInviteAsync(
        Guid broadcasterId,
        string channelId,
        CancellationToken ct = default
    );
}
