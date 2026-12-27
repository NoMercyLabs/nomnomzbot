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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// Application service for moderation actions and auto-moderation rule management.
/// </summary>
public interface IModerationService
{
    /// <summary>
    /// Timeout a user in a channel. Signed with the acting <paramref name="operatorUserId"/>'s OWN Twitch token
    /// (Twitch's mod ledger attributes it to them, and it works on any channel they moderate), while the local
    /// mod-log record is attributed to <paramref name="moderatorId"/>.
    /// </summary>
    Task<Result<ModerationActionResult>> TimeoutAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        int durationSeconds,
        string? reason = null,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Ban a user from a channel. Signed with the acting <paramref name="operatorUserId"/>'s OWN Twitch token
    /// (Twitch's mod ledger attributes it to them, and it works on any channel they moderate), while the local
    /// mod-log record is attributed to <paramref name="moderatorId"/>.
    /// </summary>
    Task<Result<ModerationActionResult>> BanAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string? reason = null,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Unban a user in a channel. Signed with the acting <paramref name="operatorUserId"/>'s OWN Twitch token
    /// (Twitch's mod ledger attributes it to them, and it works on any channel they moderate), while the local
    /// mod-log record is attributed to <paramref name="moderatorId"/>. <paramref name="platform"/> is the
    /// platform <paramref name="targetUserId"/> belongs to; null means the channel's own platform, or YouTube
    /// when the bot banned that id there. A platform with no ban for this channel lifts nothing (NOT_FOUND).
    /// </summary>
    Task<Result<ModerationActionResult>> UnbanAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string? moderatorId = null,
        CancellationToken cancellationToken = default,
        string? platform = null
    );

    /// <summary>Create an auto-moderation rule.</summary>
    Task<Result<ModerationRuleDetail>> CreateRuleAsync(
        string broadcasterId,
        CreateModerationRuleRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Delete an auto-moderation rule.</summary>
    Task<Result> DeleteRuleAsync(
        string broadcasterId,
        int ruleId,
        string? actorId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Update an existing moderation rule.</summary>
    Task<Result<ModerationRuleDetail>> UpdateRuleAsync(
        string broadcasterId,
        int ruleId,
        UpdateModerationRuleRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>List all moderation rules in a channel.</summary>
    Task<Result<PagedList<ModerationRuleListItem>>> ListRulesAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get moderation action history for a channel.</summary>
    Task<Result<PagedList<ModerationActionLog>>> GetActionsAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get the auto-moderation config (link filter, caps filter, banned phrases, emote spam).</summary>
    Task<Result<AutomodConfigDto>> GetAutomodConfigAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Save the auto-moderation config, upserting the four built-in rule types.</summary>
    Task<Result<AutomodConfigDto>> SaveAutomodConfigAsync(
        string broadcasterId,
        AutomodConfigDto config,
        CancellationToken cancellationToken = default
    );

    /// <summary>List users permanently banned in a channel, read live from the Twitch moderation API.</summary>
    Task<Result<List<BannedUserDto>>> GetBannedUsersAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>List the channel's blocked terms (text only), read live from the Twitch moderation API as the operator.</summary>
    Task<Result<List<string>>> GetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Add a blocked term on Twitch as the operator and return the refreshed list.</summary>
    Task<Result<List<string>>> AddBlockedTermAsync(
        string broadcasterId,
        Guid operatorUserId,
        string text,
        CancellationToken cancellationToken = default
    );

    /// <summary>Remove a blocked term (matched by its text) on Twitch as the operator and return the refreshed list.</summary>
    Task<Result<List<string>>> RemoveBlockedTermAsync(
        string broadcasterId,
        Guid operatorUserId,
        string text,
        CancellationToken cancellationToken = default
    );

    /// <summary>The channel's current Shield Mode activation, read live from the Twitch moderation API as the operator.</summary>
    Task<Result<bool>> GetShieldModeAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Activate or deactivate Shield Mode on Twitch as the operator and return the applied state.</summary>
    Task<Result<bool>> SetShieldModeAsync(
        string broadcasterId,
        Guid operatorUserId,
        bool isActive,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// List the channel's unban requests filtered by <paramref name="status"/> (pending / approved / denied /
    /// acknowledged / canceled), read live from the Twitch moderation API as the operator.
    /// </summary>
    Task<Result<List<UnbanRequestDto>>> GetUnbanRequestsAsync(
        string broadcasterId,
        Guid operatorUserId,
        string status,
        CancellationToken cancellationToken = default
    );

    /// <summary>Approve or deny an unban request on Twitch as the operator, returning the resolved request.</summary>
    /// <summary>
    /// Approves or denies an unban request. Approving requires <paramref name="confirm"/> to be explicitly
    /// true — it reverses a ban instantly with no client-side undo, so a bare approval intent with no
    /// confirmation is rejected before any Twitch call is made. Denial needs no confirmation.
    /// </summary>
    Task<Result<UnbanRequestDto>> ResolveUnbanRequestAsync(
        string broadcasterId,
        Guid operatorUserId,
        string unbanRequestId,
        bool approve,
        bool confirm,
        string? note,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Warn a chatter on Twitch (gating their chat until they acknowledge it) and record it to the mod log. Signed
    /// with the acting <paramref name="operatorUserId"/>'s OWN Twitch token, while the local record is attributed to
    /// <paramref name="moderatorId"/>.
    /// </summary>
    Task<Result<ModerationActionResult>> WarnUserAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string reason,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Flag a chatter as suspicious on Twitch as the operator (<c>active_monitoring</c> or <c>restricted</c>), returning the applied status.</summary>
    Task<Result<SuspiciousStatusDto>> SetSuspiciousStatusAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string status,
        CancellationToken cancellationToken = default
    );

    /// <summary>The suspicious-user flag Twitch last reported for a chatter in this channel; <c>none</c> when there is none.</summary>
    Task<Result<SuspiciousFlagDto>> GetSuspiciousFlagAsync(
        string broadcasterId,
        string targetUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Clear a chatter's suspicious-user flag on Twitch as the operator, returning the resulting status.</summary>
    Task<Result<SuspiciousStatusDto>> ClearSuspiciousStatusAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Sets (upserts) a viewer's bot-side standing (J.12): <c>muted</c> | <c>shadowbanned</c> |
    /// <c>blacklisted</c>. Rejects the broadcaster themselves (CONFLICT). Appends a system note as the
    /// audit trail and refreshes the in-process enforcement cache — live without a restart. Never calls
    /// Helix; Twitch-native ban/timeout stay separate.
    /// </summary>
    Task<Result<ModerationStandingDto>> SetModerationStandingAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string provider,
        string standing,
        string? reason,
        CancellationToken cancellationToken = default
    );

    /// <summary>Clears a viewer's bot-side standing back to normal (row delete), with the same audit + cache refresh.</summary>
    Task<Result> ClearModerationStandingAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string provider,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The per-user moderation summary for the mod panel — the bot's recorded actions against one viewer (counts +
    /// the most recent). The bot's own history, NOT Twitch's complete record.
    /// </summary>
    Task<Result<UserModerationContextDto>> GetUserContextAsync(
        string broadcasterId,
        string targetTwitchUserId,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    );

    /// <summary>List the moderator notes about a viewer, pinned notes first then most-recent.</summary>
    Task<Result<List<UserNoteDto>>> ListUserNotesAsync(
        string broadcasterId,
        string subjectTwitchUserId,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    );

    /// <summary>Add a moderator note about a viewer, attributed to the acting moderator.</summary>
    Task<Result<UserNoteDto>> AddUserNoteAsync(
        string broadcasterId,
        string subjectTwitchUserId,
        CreateUserNoteRequest request,
        string? authorId = null,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    );

    /// <summary>Edit a moderator note's text and/or pinned state.</summary>
    Task<Result<UserNoteDto>> UpdateUserNoteAsync(
        string broadcasterId,
        int noteId,
        UpdateUserNoteRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Delete a moderator note.</summary>
    Task<Result> DeleteUserNoteAsync(
        string broadcasterId,
        int noteId,
        CancellationToken cancellationToken = default
    );

    // ─── Moderator roster ───────────────────────────────────────────────────────

    /// <summary>List the channel's current Twitch moderators, read live from the Twitch moderation API.</summary>
    Task<Result<List<ModeratorDto>>> GetModeratorsAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Grant a viewer moderator privileges on Twitch. Twitch's Add Channel Moderator requires the
    /// BROADCASTER'S OWN token (not delegable to an operator's), so this always signs with the channel's
    /// own stored token, unlike most other actions on this interface.
    /// </summary>
    Task<Result> AddModeratorAsync(
        string broadcasterId,
        string targetTwitchUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Revoke a moderator's privileges on Twitch. Same broadcaster-token requirement as <see cref="AddModeratorAsync"/>.</summary>
    Task<Result> RemoveModeratorAsync(
        string broadcasterId,
        string targetTwitchUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Clear every message from the channel's chat room via the Twitch moderation API (Clear Chat).</summary>
    Task<Result> ClearChatAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );
}
