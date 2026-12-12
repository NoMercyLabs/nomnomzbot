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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The per-channel Discord subsystem surface (discord.md §5): guild links (both-opt-in handshake), notification
/// rules, self-assign notify roles + member opt-in, and the dispatch log. Tenant <c>channelId</c> is resolved
/// and authorized by <c>TenantResolutionMiddleware</c> (Gate 1); the per-route floor is the
/// <c>[RequireAction]</c> Gate-2 key (<c>discord:*:read</c> = Moderator, <c>discord:*:write</c> /
/// <c>discord:optin:write</c> = LeadModerator). The OAuth bot-install <c>/connect</c> + callback live in
/// <see cref="DiscordOAuthController"/>, not here.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId:guid}/discord")]
[Authorize]
[Tags("Discord")]
public class DiscordController : BaseController
{
    private readonly IDiscordGuildService _guilds;
    private readonly IDiscordNotificationConfigService _configs;
    private readonly IDiscordLiveRoleConfigService _liveRoles;
    private readonly IDiscordNotificationRoleService _roles;
    private readonly IDiscordNotificationDispatcher _dispatcher;
    private readonly IDiscordGuildDirectoryService _directory;
    private readonly IDiscordPresenceStatus _presenceStatus;

    public DiscordController(
        IDiscordGuildService guilds,
        IDiscordNotificationConfigService configs,
        IDiscordLiveRoleConfigService liveRoles,
        IDiscordNotificationRoleService roles,
        IDiscordNotificationDispatcher dispatcher,
        IDiscordGuildDirectoryService directory,
        IDiscordPresenceStatus presenceStatus
    )
    {
        _guilds = guilds;
        _configs = configs;
        _liveRoles = liveRoles;
        _roles = roles;
        _dispatcher = dispatcher;
        _directory = directory;
        _presenceStatus = presenceStatus;
    }

    // ── Connections ─────────────────────────────────────────────────────────

    /// <summary>List the channel's linked Discord guild connections.</summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("connections")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordGuildConnectionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetConnections(Guid channelId, CancellationToken ct) =>
        ResultResponse(await _guilds.GetConnectionsAsync(channelId, ct));

    /// <summary>Fetch a single Discord guild connection by id.</summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("connections/{connectionId:guid}")]
    [ProducesResponseType<StatusResponseDto<DiscordGuildConnectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConnection(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _guilds.GetConnectionAsync(channelId, connectionId, ct));

    /// <summary>Record the Discord server admin's consent on a guild connection — the server half of the both-opt-in handshake.</summary>
    [RequireAction("discord:connection:write")]
    [HttpPost("connections/{connectionId:guid}/server-consent")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveServerConsent(
        Guid channelId,
        Guid connectionId,
        [FromBody] ServerConsentRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _guilds.ApproveServerConsentAsync(
                channelId,
                connectionId,
                request.ApprovedByDiscordUserId,
                ct
            )
        );

    /// <summary>Withdraw the Discord server's consent from a guild connection, halting notifications until re-approved.</summary>
    [RequireAction("discord:connection:write")]
    [NotDestructive(
        "Clears the guild consent flag on the connection; no rows are deleted and consent can be re-granted."
    )]
    [HttpDelete("connections/{connectionId:guid}/server-consent")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeServerConsent(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _guilds.RevokeServerConsentAsync(channelId, connectionId, ct));

    /// <summary>Toggle the streamer's side of a guild connection on or off — the streamer half of the both-opt-in handshake.</summary>
    [RequireAction("discord:connection:write")]
    [HttpPut("connections/{connectionId:guid}/streamer-enabled")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStreamerEnabled(
        Guid channelId,
        Guid connectionId,
        [FromBody] StreamerEnabledRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _guilds.SetStreamerEnabledAsync(channelId, connectionId, request.Enabled, ct)
        );

    /// <summary>Turn "Post live members" on or off: when on, members of the linked server who go live on Twitch are posted with this server's go-live rule.</summary>
    [RequireAction("discord:connection:write")]
    [HttpPut("connections/{connectionId:guid}/post-live-members")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetPostLiveMembers(
        Guid channelId,
        Guid connectionId,
        [FromBody] PostLiveMembersRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _guilds.SetPostLiveMembersAsync(channelId, connectionId, request.Enabled, ct)
        );

    /// <summary>State of the Discord presence feed, with a plain notice when the privileged intents are off in the developer portal.</summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("presence-status")]
    [ProducesResponseType<StatusResponseDto<DiscordPresenceStatusDto>>(StatusCodes.Status200OK)]
    public IActionResult GetPresenceStatus() =>
        ResultResponse(Result.Success(_presenceStatus.Current));

    /// <summary>
    /// Real, counted blast radius for disconnecting this Discord guild - what STOPS WORKING, not just rows removed (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [RequireAction("discord:connection:read")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("connections/{connectionId:guid}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDisconnectBlastRadius(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _guilds.GetDisconnectBlastRadiusAsync(channelId, connectionId, ct));

    /// <summary>Disconnect a Discord guild from the channel entirely. The confirm step calls
    /// <see cref="GetDisconnectBlastRadius"/> first and shows what stops working before this runs.</summary>
    [RequireAction("discord:connection:write")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("connections/{connectionId:guid}")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Disconnect(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _guilds.DisconnectAsync(channelId, connectionId, ct));

    // ── Guild directory (live pickers — proxied reads, nothing persisted) ────

    /// <summary>
    /// Ask Discord whether the bot is in the linked server right now and store the answer. The connection page
    /// calls it when it opens, so a bot that was kicked (or never joined) shows the add-the-bot step first.
    /// </summary>
    [RequireAction("discord:connection:read")]
    [HttpPost("connections/{connectionId:guid}/presence")]
    [ProducesResponseType<StatusResponseDto<DiscordBotPresenceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshPresence(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _directory.RefreshPresenceAsync(channelId, connectionId, ct));

    /// <summary>Read the linked guild's live profile from Discord.</summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("connections/{connectionId:guid}/guild")]
    [ProducesResponseType<StatusResponseDto<DiscordGuildInfoDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGuild(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _directory.GetGuildAsync(channelId, connectionId, ct));

    /// <summary>List the linked guild's live roles, for the notify-role picker.</summary>
    [RequireAction("discord:role:read")]
    [HttpGet("connections/{connectionId:guid}/guild/roles")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordGuildRoleDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetGuildRoles(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _directory.GetGuildRolesAsync(channelId, connectionId, ct));

    /// <summary>List the linked guild's live channels, for the target/button channel pickers.</summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("connections/{connectionId:guid}/guild/channels")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordGuildChannelDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetGuildChannels(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _directory.GetGuildChannelsAsync(channelId, connectionId, ct));

    /// <summary>
    /// List the linked guild's live roles, each carrying whether the bot can actually assign it right now
    /// (S055c) — a role sitting above the bot in the hierarchy, or a bot missing Manage Roles, is flagged with
    /// the actionable reason instead of looking selectable and silently failing at go-live time.
    /// </summary>
    [RequireAction("discord:role:read")]
    [HttpGet("connections/{connectionId:guid}/guild/roles/assignable")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordAssignableRoleDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetAssignableGuildRoles(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _directory.GetAssignableGuildRolesAsync(channelId, connectionId, ct));

    /// <summary>
    /// List the linked guild's live channels, each carrying whether the bot can actually post in it right now
    /// (S055c) — computed from the bot's effective permissions in that channel, including per-channel
    /// permission overwrites that guild-level permissions alone would not catch.
    /// </summary>
    [RequireAction("discord:connection:read")]
    [HttpGet("connections/{connectionId:guid}/guild/channels/postable")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordPostableChannelDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetPostableGuildChannels(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) =>
        ResultResponse(await _directory.GetPostableGuildChannelsAsync(channelId, connectionId, ct));

    // ── Notification configs ──────────────────────────────────────────────────

    /// <summary>List the events the server can post to Discord for, with each one's message placeholders.</summary>
    [RequireAction("discord:config:read")]
    [HttpGet("triggers")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordNotificationTriggerDto>>>(
        StatusCodes.Status200OK
    )]
    public IActionResult GetTriggers(Guid channelId) => ResultResponse(_configs.GetTriggers());

    /// <summary>List the notification rules configured on a guild connection.</summary>
    [RequireAction("discord:config:read")]
    [HttpGet("connections/{connectionId:guid}/configs")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordNotificationConfigDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetConfigs(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _configs.GetConfigsAsync(channelId, connectionId, ct));

    /// <summary>Create a notification rule on a guild connection.</summary>
    [RequireAction("discord:config:write")]
    [HttpPost("connections/{connectionId:guid}/configs")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateConfig(
        Guid channelId,
        Guid connectionId,
        [FromBody] CreateDiscordNotificationConfigRequest request,
        CancellationToken ct
    ) => ResultResponse(await _configs.CreateConfigAsync(channelId, connectionId, request, ct));

    /// <summary>Update an existing notification rule.</summary>
    [RequireAction("discord:config:write")]
    [HttpPut("configs/{configId:guid}")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateConfig(
        Guid channelId,
        Guid configId,
        [FromBody] UpdateDiscordNotificationConfigRequest request,
        CancellationToken ct
    ) => ResultResponse(await _configs.UpdateConfigAsync(channelId, configId, request, ct));

    /// <summary>Delete a notification rule from the channel.</summary>
    [RequireAction("discord:config:write")]
    [NotDestructive(
        "Deletes one DiscordNotificationConfig row; no entity carries a DiscordNotificationConfigId FK (dispatch rows key on StreamId)."
    )]
    [HttpDelete("configs/{configId:guid}")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteConfig(
        Guid channelId,
        Guid configId,
        CancellationToken ct
    ) => ResultResponse(await _configs.DeleteConfigAsync(channelId, configId, ct));

    /// <summary>Render a preview of a notification rule's message without dispatching it to Discord.</summary>
    [RequireAction("discord:config:read")]
    [HttpGet("configs/{configId:guid}/preview")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationPreviewDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> PreviewConfig(
        Guid channelId,
        Guid configId,
        CancellationToken ct
    ) => ResultResponse(await _configs.PreviewAsync(channelId, configId, ct));

    // ── Live-role rule ────────────────────────────────────────────────────────

    /// <summary>Read the "currently live" role rule of a guild connection (empty when none is set).</summary>
    [RequireAction("discord:config:read")]
    [HttpGet("connections/{connectionId:guid}/live-role")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordLiveRoleConfigDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetLiveRole(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _liveRoles.GetAsync(channelId, connectionId, ct));

    /// <summary>Create the "currently live" role rule of a guild connection.</summary>
    [RequireAction("discord:config:write")]
    [HttpPost("connections/{connectionId:guid}/live-role")]
    [ProducesResponseType<StatusResponseDto<DiscordLiveRoleConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateLiveRole(
        Guid channelId,
        Guid connectionId,
        [FromBody] CreateDiscordLiveRoleConfigRequest request,
        CancellationToken ct
    ) => ResultResponse(await _liveRoles.CreateAsync(channelId, connectionId, request, ct));

    /// <summary>Update the "currently live" role rule of a guild connection.</summary>
    [RequireAction("discord:config:write")]
    [HttpPut("connections/{connectionId:guid}/live-role")]
    [ProducesResponseType<StatusResponseDto<DiscordLiveRoleConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateLiveRole(
        Guid channelId,
        Guid connectionId,
        [FromBody] UpdateDiscordLiveRoleConfigRequest request,
        CancellationToken ct
    ) => ResultResponse(await _liveRoles.UpdateAsync(channelId, connectionId, request, ct));

    /// <summary>Delete the "currently live" role rule of a guild connection.</summary>
    [RequireAction("discord:config:write")]
    [NotDestructive(
        "Deletes one DiscordLiveRoleConfig row; nothing references it, and a rule whose role is applied right now is refused."
    )]
    [HttpDelete("connections/{connectionId:guid}/live-role")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteLiveRole(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _liveRoles.DeleteAsync(channelId, connectionId, ct));

    // ── Notify roles + opt-in ─────────────────────────────────────────────────

    /// <summary>List the self-assign notify roles defined on a guild connection.</summary>
    [RequireAction("discord:role:read")]
    [HttpGet("connections/{connectionId:guid}/roles")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<DiscordNotificationRoleDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetRoles(
        Guid channelId,
        Guid connectionId,
        CancellationToken ct
    ) => ResultResponse(await _roles.GetRolesAsync(channelId, connectionId, ct));

    /// <summary>Create a self-assign notify role on a guild connection.</summary>
    [RequireAction("discord:role:write")]
    [HttpPost("connections/{connectionId:guid}/roles")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRole(
        Guid channelId,
        Guid connectionId,
        [FromBody] CreateDiscordNotificationRoleRequest request,
        CancellationToken ct
    ) => ResultResponse(await _roles.CreateRoleAsync(channelId, connectionId, request, ct));

    /// <summary>Update a self-assign notify role's settings.</summary>
    [RequireAction("discord:role:write")]
    [HttpPut("roles/{roleId:guid}")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRole(
        Guid channelId,
        Guid roleId,
        [FromBody] UpdateDiscordNotificationRoleRequest request,
        CancellationToken ct
    ) => ResultResponse(await _roles.UpdateRoleAsync(channelId, roleId, request, ct));

    /// <summary>Delete a self-assign notify role.</summary>
    [RequireAction("discord:role:write")]
    [NotDestructive(
        "Deletes one Discord notification-role row; no entity carries a role-config FK."
    )]
    [HttpDelete("roles/{roleId:guid}")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteRole(
        Guid channelId,
        Guid roleId,
        CancellationToken ct
    ) => ResultResponse(await _roles.DeleteRoleAsync(channelId, roleId, ct));

    /// <summary>Post the role's opt-in button message to a chosen Discord channel.</summary>
    [RequireAction("discord:role:write")]
    [HttpPost("roles/{roleId:guid}/button")]
    [ProducesResponseType<StatusResponseDto<DiscordNotificationRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PostOptInButton(
        Guid channelId,
        Guid roleId,
        [FromBody] PostOptInButtonRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _roles.PostOptInButtonAsync(channelId, roleId, request.ButtonChannelId, ct)
        );

    /// <summary>Opt a Discord member into a notify role, recording the opt-in source.</summary>
    [RequireAction("discord:optin:write")]
    [HttpPost("roles/{roleId:guid}/opt-in")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptIn(
        Guid channelId,
        Guid roleId,
        [FromBody] DiscordMemberOptInRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _roles.OptInMemberAsync(
                channelId,
                roleId,
                request.DiscordMemberId,
                request.Source,
                ct
            )
        );

    /// <summary>Opt a Discord member out of a notify role, recording the opt-out source.</summary>
    [RequireAction("discord:optin:write")]
    [HttpPost("roles/{roleId:guid}/opt-out")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptOut(
        Guid channelId,
        Guid roleId,
        [FromBody] DiscordMemberOptInRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _roles.OptOutMemberAsync(
                channelId,
                roleId,
                request.DiscordMemberId,
                request.Source,
                ct
            )
        );

    // ── Dispatch log ──────────────────────────────────────────────────────────

    /// <summary>List a guild connection's notification dispatch log, paginated.</summary>
    [RequireAction("discord:dispatch:read")]
    [HttpGet("connections/{connectionId:guid}/dispatch-log")]
    [ProducesResponseType<PaginatedResponse<DiscordDispatchLogDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDispatchLog(
        Guid channelId,
        Guid connectionId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        Result<PagedList<DiscordDispatchLogDto>> result = await _dispatcher.GetDispatchLogAsync(
            channelId,
            connectionId,
            request.Page,
            request.Take,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }
}
