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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The J.4/J.5 moderation projections (moderation.md §3.8) — called by the moderation EVENT HANDLERS,
/// never by controllers. <c>ApplyActionAsync</c> is the incremental path (history rollup + heat accrual +
/// trust recompute in one pass); <c>RebuildAsync</c> is the admin/maintenance full rebuild from the
/// recorded actions. A subject with no local <c>User</c> row is skipped — the projection keys on the
/// resolved user, and every chatter gets a row through normal chat activity.
/// </summary>
public interface IModerationProjectionService
{
    /// <summary>
    /// Projects one moderation action: bumps the J.4 rollup for <paramref name="actionType"/>
    /// (<c>ban</c> | <c>unban</c> | <c>timeout</c> | <c>warn</c> | <c>delete_message</c> |
    /// <c>automod_denied</c> | <c>filter_hit</c> | <c>report_validated</c>), accrues its heat delta
    /// (ban +40, timeout +15, automod/filter +5, validated report +10; half-life 24 h), recomputes the
    /// J.5 trust score, fires <c>UserHeatThresholdCrossedEvent</c> on an UPWARD crossing of the channel's
    /// configured threshold, and appends one row to the queryable <c>ModerationHistoryEntry</c> log (owner
    /// punch list 2026-09-08 §3) — this is the single choke point every ban/timeout/unban/warn already
    /// funnels through regardless of source (bot-issued, Twitch-side, Kick, legacy import), so it is also
    /// the single place the per-action history log is written from.
    /// </summary>
    Task<Result> ApplyActionAsync(
        Guid broadcasterId,
        string subjectTwitchUserId,
        string actionType,
        DateTime occurredAtUtc,
        string? moderatorTwitchUserId = null,
        string? moderatorDisplayName = null,
        string? reason = null,
        int? durationSeconds = null,
        string? subjectProvider = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// Records a deleted chat line as <c>delete_message</c> against its author. The platform echo, the
    /// moderator notice and the dashboard delete all report the same line, in any order: it is counted once,
    /// and a later report only adds the moderator's name. A line the bot never stored is skipped.
    /// </summary>
    Task<Result> ApplyDeletionAsync(
        Guid broadcasterId,
        string messageId,
        DateTime occurredAtUtc,
        string? moderatorTwitchUserId = null,
        string? moderatorDisplayName = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// Records that the subject acknowledged a warning (<c>channel.warning.acknowledge</c>): stamps the latest
    /// still-open <c>warn</c> history row at or before <paramref name="acknowledgedAtUtc"/>. With no such warning
    /// the acknowledgement is appended as its own <c>warn_ack</c> row so it is not lost. Never bumps the rollup
    /// or heat. A subject with no local <c>User</c> row is skipped, like <see cref="ApplyActionAsync"/>.
    /// </summary>
    Task<Result> AcknowledgeWarningAsync(
        Guid broadcasterId,
        string subjectTwitchUserId,
        DateTime acknowledgedAtUtc,
        string? subjectProvider = null,
        CancellationToken ct = default
    );

    /// <summary>Recomputes the J.5 trust score for one subject from the current J.4 rollup (heat untouched).</summary>
    Task<Result> RecomputeTrustAsync(
        Guid broadcasterId,
        Guid subjectUserId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Full rebuild of both projections for a channel from the recorded <c>moderation_action</c> rows.
    /// Heat is transient (decayed) state and resets to zero — the rollup and trust are the durable truth.
    /// </summary>
    Task<Result> RebuildAsync(Guid broadcasterId, CancellationToken ct = default);
}
