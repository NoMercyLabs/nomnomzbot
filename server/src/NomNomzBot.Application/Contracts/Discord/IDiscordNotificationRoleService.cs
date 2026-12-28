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
/// Self-assign notify roles + member opt-in management (discord.md §3.3). Opt-in/out push the Discord role via
/// <c>IDiscordBotGateway</c> and publish <c>DiscordMemberOptInChangedEvent</c>.
/// </summary>
public interface IDiscordNotificationRoleService
{
    /// <summary>All notify roles for a connection (with live opt-in counts). Read-only.</summary>
    Task<Result<IReadOnlyList<DiscordNotificationRoleDto>>> GetRolesAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    );

    /// <summary>
    /// The notify role a pipeline step names by its Discord server and Discord role. <c>DISCORD_SERVER_NOT_LINKED</c>
    /// or <c>DISCORD_LINK_INACTIVE</c> when the bot may not act on that server; <c>NOT_FOUND</c> when the role is not
    /// on the channel's Discord page.
    /// </summary>
    Task<Result<Guid>> FindRoleIdAsync(
        Guid broadcasterId,
        string guildId,
        string discordRoleId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Registers a Discord role as the per-streamer notify role. <c>ALREADY_EXISTS</c> if
    /// (GuildConnectionId, DiscordRoleId) exists. Does NOT post the button.
    /// </summary>
    Task<Result<DiscordNotificationRoleDto>> CreateRoleAsync(
        Guid broadcasterId,
        Guid connectionId,
        CreateDiscordNotificationRoleRequest request,
        CancellationToken ct = default
    );

    /// <summary>Updates <c>RoleName</c> / <c>SelfAssignEnabled</c> / <c>DmEnabled</c>. <c>NOT_FOUND</c> if absent.</summary>
    Task<Result<DiscordNotificationRoleDto>> UpdateRoleAsync(
        Guid broadcasterId,
        Guid roleId,
        UpdateDiscordNotificationRoleRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Soft-deletes the notify role; configs referencing it via <c>PingRoleId</c> are nulled in the same
    /// transaction. <c>NOT_FOUND</c> if absent.
    /// </summary>
    Task<Result> DeleteRoleAsync(Guid broadcasterId, Guid roleId, CancellationToken ct = default);

    /// <summary>
    /// Posts (or re-posts) the bot opt-in button to <paramref name="buttonChannelId"/> via the gateway; records
    /// the returned <c>ButtonMessageId</c> on the role row. <c>DISCORD_LINK_INACTIVE</c> when the server link is not
    /// approved or switched off.
    /// </summary>
    Task<Result<DiscordNotificationRoleDto>> PostOptInButtonAsync(
        Guid broadcasterId,
        Guid roleId,
        string buttonChannelId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Records a member opt-in (idempotent on (role, member)); assigns the Discord role via the gateway;
    /// publishes <c>DiscordMemberOptInChangedEvent(true)</c>. <c>DISCORD_LINK_INACTIVE</c> when the server link is
    /// not approved or switched off.
    /// </summary>
    Task<Result> OptInMemberAsync(
        Guid broadcasterId,
        Guid roleId,
        string discordMemberId,
        string source,
        CancellationToken ct = default
    );

    /// <summary>
    /// Records an opt-out; removes the Discord role via the gateway; publishes
    /// <c>DiscordMemberOptInChangedEvent(false)</c>. <c>NOT_FOUND</c> if no opt-in row.
    /// </summary>
    Task<Result> OptOutMemberAsync(
        Guid broadcasterId,
        Guid roleId,
        string discordMemberId,
        string source,
        CancellationToken ct = default
    );
}
