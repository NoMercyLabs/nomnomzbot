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
/// A moderator's list ban across every channel they moderate, one batch per channel (chat-client.md §3.5). Bans
/// run at once in the moderator's own channel, in the attacked channel(s), and in every channel that is offline.
/// Only a live channel is held back, so its stream is not disrupted: its chat is told (when the bot is there), and
/// the bans run when its broadcaster, a lead moderator or an editor types <c>!allow massban</c>, or when the stream
/// ends. <c>!disallow massban</c> stops them. Opt-in only (owner 2026-10-06): besides the moderator's own and the
/// attacked channels, a channel takes part only when its owner turned <c>Channel.AcceptsModeratorMassBans</c> on,
/// or when the moderator recorded the streamer's permission (<see cref="OptInChannelAsync"/>) — the way in for a
/// channel that never joined the bot. Once the streamer signed up, only their own switch counts. A channel the
/// moderator excludes gets no batch either.
/// </summary>
public interface IMassBanConsentService
{
    /// <summary>
    /// Records, on the streamer's word, that <paramref name="broadcasterLogin"/> takes part in this moderator's mass
    /// bans. Fails when the moderator does not moderate that channel on Twitch, when its streamer signed up here
    /// (then only the streamer's own switch counts), or when the note is empty. Recording twice updates the note.
    /// </summary>
    Task<Result<ModeratorMassBanOptInRecord>> OptInChannelAsync(
        Guid operatorUserId,
        string broadcasterLogin,
        string note,
        CancellationToken ct = default
    );

    /// <summary>
    /// Sends the chat notices of queued batches, at most 20 per 30 seconds across every sweep, oldest first. The
    /// background worker calls it every few seconds so a sweep request never waits on chat. Returns how many
    /// notices went out.
    /// </summary>
    Task<int> SendPendingNoticesAsync(CancellationToken ct = default);

    /// <summary>Removes the moderator's opt-in for that channel; false when there was none.</summary>
    Task<bool> RemoveOptInAsync(
        Guid operatorUserId,
        string broadcasterLogin,
        CancellationToken ct = default
    );

    /// <summary>
    /// How this moderator's batches went, newest first: per channel the counts, and for each account Twitch has not
    /// banned yet the reason (<see cref="MassBanTargetStatus"/>). Banned accounts are counted, not listed.
    /// </summary>
    Task<IReadOnlyList<MassBanBatchReport>> ListBatchesAsync(
        Guid operatorUserId,
        CancellationToken ct = default
    );

    /// <summary>Every channel this moderator opted in on a streamer's word.</summary>
    Task<IReadOnlyList<ModeratorMassBanOptInRecord>> ListOptInsAsync(
        Guid operatorUserId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Lists every channel the moderator moderates with the status a request would give it, so channels can be
    /// excluded before anything is banned. Fails when the channels or their live state cannot be read from Twitch.
    /// </summary>
    Task<Result<IReadOnlyList<MassBanChannelPreview>>> PreviewAsync(
        Guid operatorUserId,
        MassBanScope scope,
        CancellationToken ct = default
    );

    /// <summary>
    /// Creates one batch per included channel, as described on the interface. Duplicate accounts are dropped.
    /// Fails when the list is empty, holds more than 1000 accounts or a non-numeric id, or when the moderated
    /// channels or their live state cannot be read from Twitch.
    /// </summary>
    Task<Result<MassBanSweepResult>> RequestAsync(
        Guid operatorUserId,
        string operatorDisplayName,
        IReadOnlyList<MassBanTarget> targets,
        MassBanScope scope,
        CancellationToken ct = default
    );

    /// <summary>
    /// <see cref="RequestAsync"/> behind the confirm step: the caller must echo <paramref name="confirmedCount"/>, the
    /// number of different accounts it showed the moderator. A missing or different count is refused with nothing
    /// banned or queued. Any list size up to the cap runs after the confirm; there is no lead-only floor (owner 2026-10-10).
    /// </summary>
    Task<Result<MassBanSweepResult>> RequestConfirmedAsync(
        Guid operatorUserId,
        string operatorDisplayName,
        IReadOnlyList<MassBanTarget> targets,
        MassBanScope scope,
        int? confirmedCount,
        CancellationToken ct = default
    );

    /// <summary>Approves every held, undecided batch of the channel, so its bans run now.</summary>
    Task<MassBanDecision> ApproveAsync(
        Guid channelId,
        string decidedByDisplayName,
        CancellationToken ct = default
    );

    /// <summary>Declines every held, undecided batch of the channel; the accounts not yet banned stay unbanned.</summary>
    Task<MassBanDecision> DeclineAsync(
        Guid channelId,
        string decidedByDisplayName,
        CancellationToken ct = default
    );
}

/// <summary>One account to ban, with the reason Twitch shows (for example where and when it followed).</summary>
public sealed record MassBanTarget(string TwitchUserId, string Reason);

/// <summary>
/// Which channels a mass ban touches: the attacked list is ignored (a channel is attacked only while a lockdown window is open on it); the excluded channels
/// get nothing. Both are Twitch logins, matched without case.
/// </summary>
public sealed record MassBanScope(
    IReadOnlyCollection<string> AttackedChannelLogins,
    IReadOnlyCollection<string> ExcludedChannelLogins
);

/// <summary>One moderated channel and the <see cref="MassBanChannelStatus"/> a request would give it.</summary>
public sealed record MassBanChannelPreview(
    string BroadcasterId,
    string BroadcasterLogin,
    string Status,
    string? OptIn,
    bool IsOwnChannel,
    bool IsAttacked,
    bool IsLive,
    bool UsesBot
);

/// <summary>What happened in each channel of a sweep.</summary>
public sealed record MassBanSweepResult(IReadOnlyList<MassBanChannelOutcome> Channels);

/// <summary>
/// One channel's outcome: its login, a <see cref="MassBanChannelStatus"/> value, and the number of accounts
/// queued there (0 for a channel that was skipped).
/// </summary>
public sealed record MassBanChannelOutcome(string BroadcasterLogin, string Status, int Accounts);

/// <summary>The answer to <c>!allow massban</c> or <c>!disallow massban</c>.</summary>
public sealed record MassBanDecision(MassBanDecisionStatus Status, int Accounts);

public enum MassBanDecisionStatus
{
    /// <summary>The channel has no open batch.</summary>
    NothingPending,

    Approved,

    Declined,
}

/// <summary>The status strings of <see cref="MassBanChannelOutcome.Status"/> and <see cref="MassBanChannelPreview.Status"/>.</summary>
public static class MassBanChannelStatus
{
    /// <summary>Own channel, attacked channel or offline channel: the bans run now.</summary>
    public const string Banning = "banning";

    /// <summary>A live channel with the bot: its chat is asked; the bans wait for an answer or the stream end.</summary>
    public const string AwaitingApproval = "awaiting_approval";

    /// <summary>A live channel whose chat cannot be asked: the bans run when the stream ends.</summary>
    public const string HeldUntilOffline = "held_until_offline";

    /// <summary>The moderator left this channel out.</summary>
    public const string Excluded = "excluded";

    /// <summary>Nobody opted this channel in: neither its owner nor the moderator on the streamer's word.</summary>
    public const string NotOptedIn = "not_opted_in";

    /// <summary>
    /// Every account of the request is already banned or restricted here: no call, no hold, no notice. Accounts that
    /// an earlier list or nuke holds are noted, so they stay when that one is taken back.
    /// </summary>
    public const string AlreadyBanned = "already_banned";
}

/// <summary>Why a channel takes part in a mass ban (<see cref="MassBanChannelPreview.OptIn"/>); null when it does not.</summary>
public static class MassBanOptInSource
{
    /// <summary>The moderator's own channel.</summary>
    public const string Own = "own";

    /// <summary>Named as attacked in this request: the moderator's own call for this run.</summary>
    public const string Attacked = "attacked";

    /// <summary>The channel's owner turned <c>AcceptsModeratorMassBans</c> on in the dashboard.</summary>
    public const string Owner = "owner";

    /// <summary>The moderator recorded the streamer's permission (<c>ModeratorMassBanOptIn</c>).</summary>
    public const string Moderator = "moderator";
}

/// <summary>One batch's progress: the counts per outcome and the accounts that are not banned (yet).</summary>
public sealed record MassBanBatchReport(
    Guid BatchId,
    string ChannelLogin,
    string RequestedBy,
    bool StartedByYou,
    DateTime RequestedAt,
    DateTime? CompletedAt,
    int Total,
    int Banned,
    int Failed,
    int Retrying,
    int Waiting,
    IReadOnlyList<MassBanTargetReport> Targets
);

/// <summary>An account that is not banned: its status, how often Twitch was asked, why it failed, and the next try.</summary>
public sealed record MassBanTargetReport(
    string TwitchUserId,
    string Status,
    int Attempts,
    string? Error,
    DateTime? NextAttemptAt
);

/// <summary>The status strings of <see cref="MassBanTargetReport.Status"/>.</summary>
public static class MassBanTargetStatus
{
    /// <summary>Twitch refused, or kept failing until the last attempt; the error says why.</summary>
    public const string Failed = "failed";

    /// <summary>A transient failure (429, 5xx, network) is waiting for its next attempt.</summary>
    public const string Retrying = "retrying";

    /// <summary>Not tried yet.</summary>
    public const string Waiting = "waiting";

    /// <summary>Banned or restricted, as asked; counted, never listed.</summary>
    public const string Banned = "banned";

    /// <summary>The list is being taken back; this account is not lifted yet.</summary>
    public const string TakingBack = "taking_back";

    /// <summary>The list was taken back, but Twitch refused to lift this account; the error says why.</summary>
    public const string TakeBackFailed = "take_back_failed";

    /// <summary>The list does not hold the account (any more): lifted by hand, or taken back.</summary>
    public const string Free = "free";
}

/// <summary>A streamer's permission as recorded by the moderator, for a channel that may never have joined the bot.</summary>
public sealed record ModeratorMassBanOptInRecord(
    string BroadcasterId,
    string BroadcasterLogin,
    string Note,
    DateTime RecordedAt
);
