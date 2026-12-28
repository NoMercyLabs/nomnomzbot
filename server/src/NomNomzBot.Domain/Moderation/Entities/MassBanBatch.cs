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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Entities;

/// <summary>
/// One channel's share of a moderator's mass ban (chat-client.md §3.5). Every ban rides the moderator's own token,
/// so Twitch still decides where it is allowed. A batch for a channel that is not the moderator's own and not the
/// attacked one waits while that channel is live: it runs when someone types <c>!allow massban</c> there, or when
/// the stream ends. <c>!disallow massban</c> stops it. Deliberately NOT tenant-filtered, like
/// <see cref="NetworkNukeBatch"/>: the channel may not be a tenant at all (the bot need not serve it).
/// </summary>
public class MassBanBatch : BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>The moderator who asked; every ban is issued with this user's token.</summary>
    public Guid OperatorUserId { get; set; }

    public string OperatorDisplayName { get; set; } = string.Empty;

    /// <summary>The channel's Twitch id: the <c>broadcaster_id</c> of every ban.</summary>
    public string ChannelTwitchId { get; set; } = string.Empty;

    public string ChannelLogin { get; set; } = string.Empty;

    /// <summary>The local channel when the bot serves it, so its chat can be told and can answer.</summary>
    public Guid? ChannelId { get; set; }

    /// <summary>False for the moderator's own channel and the attacked channel: those never wait.</summary>
    public bool HoldWhileLive { get; set; }

    /// <summary>
    /// True when the bans ride the channel's own broadcaster token instead of the operator's: Twitch does not
    /// list the operator as a moderator there, but the channel joined the bot and its owner opted in.
    /// </summary>
    public bool RunsAsBroadcaster { get; set; }

    /// <summary>
    /// What the batch does to each account (<see cref="MassBanAction"/>): a ban in the moderator's own channel, a
    /// restrict anywhere else. A row without a value is a restrict, the safe side.
    /// </summary>
    public string Action { get; set; } = MassBanAction.Restrict;

    public DateTime RequestedAt { get; set; }

    /// <summary>When the channel's chat was asked; only an asked chat gets the closing line.</summary>
    public DateTime? NoticeSentAt { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public DateTime? DeclinedAt { get; set; }

    /// <summary>Who typed <c>!allow massban</c> or <c>!disallow massban</c>.</summary>
    public string? DecidedByDisplayName { get; set; }

    /// <summary>Set when every target has been processed.</summary>
    public DateTime? CompletedAt { get; set; }

    public List<MassBanBatchTarget> Targets { get; set; } = [];
}

/// <summary>What a mass-ban batch does in its channel (WP-MOD-06, spec moderation.md 2026-12-12).</summary>
public static class MassBanAction
{
    /// <summary>The moderator's own channel: the account is banned.</summary>
    public const string Ban = "ban";

    /// <summary>Any other opted-in channel: the account is restricted (Twitch suspicious status RESTRICTED).</summary>
    public const string Restrict = "restrict";
}

/// <summary>One account inside a <see cref="MassBanBatch"/>, with its own ban outcome.</summary>
public class MassBanBatchTarget
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MassBanBatchId { get; set; }

    public string TwitchUserId { get; set; } = string.Empty;

    /// <summary>
    /// The ban reason Twitch shows, e.g. the channel and moment the account followed. Only the moderator's own
    /// channel keeps it; it is empty everywhere else.
    /// </summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Set only once the platform answered for good (banned, or refused for a reason a retry cannot change), so a
    /// restart resumes where it stopped. A target waiting for a retry keeps this null.
    /// </summary>
    public DateTime? ProcessedAt { get; set; }

    public bool Banned { get; set; }

    /// <summary>
    /// The last failure (the reason of a refusal, or why the latest attempt is being retried), or one of the fixed
    /// notes of <see cref="MassBanTargetMark"/>.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>How many times the ban call, or the call that takes it back, was made for this account.</summary>
    public int Attempts { get; set; }

    /// <summary>
    /// When a transient failure (429, 5xx, network) is tried again; null when nothing waits. On a
    /// <see cref="Banned"/> account it says when the list is taken back there.
    /// </summary>
    public DateTime? NextAttemptAt { get; set; }
}
