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

namespace NomNomzBot.Application.Moderation.Dtos;

/// <summary>
/// A list of accounts to ban across every channel the caller moderates. <see cref="AttackedChannels"/> is ignored and
/// kept only so old clients keep working: a channel counts as attacked only while a lockdown window is open on it.
/// <see cref="ExcludedChannels"/> holds the logins the caller leaves out; those get no bans at all.
/// <see cref="ConfirmedCount"/> is the number of different accounts the caller showed the moderator to confirm; the
/// server refuses a missing count or one that differs from the list.
/// </summary>
public sealed record MassBanRequest(
    IReadOnlyList<MassBanTargetDto> Targets,
    IReadOnlyList<string>? AttackedChannels,
    IReadOnlyList<string>? ExcludedChannels,
    int? ConfirmedCount
);

/// <summary>
/// One channel the caller moderates and what a mass ban would do there (the same status values as
/// <see cref="MassBanChannelOutcomeDto"/>), with the facts behind it.
/// </summary>
public sealed record MassBanChannelPreviewDto(
    string BroadcasterId,
    string BroadcasterLogin,
    string Status,
    string? OptIn,
    bool IsOwnChannel,
    bool IsAttacked,
    bool IsLive,
    bool UsesBot
);

/// <summary>
/// One batch's progress: <c>Banned</c>, <c>Failed</c> (final), <c>Retrying</c> (waiting for a next attempt) and
/// <c>Waiting</c> (not tried yet) add up to <c>Total</c>. <c>Targets</c> lists every account that is not banned.
/// </summary>
public sealed record MassBanBatchDto(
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
    IReadOnlyList<MassBanTargetResultDto> Targets
);

/// <summary>
/// A list that is being taken back: in how many channels, how many accounts are being lifted, how many were stopped
/// before the list reached them, and how many stay because they were banned or restricted before the list.
/// The batch report says how each one went, with Twitch's own words for a refusal.
/// </summary>
public sealed record MassBanTakeBackDto(int Channels, int Lifting, int Stopped, int Kept);

/// <summary>An account not banned: <c>Status</c> is <c>failed</c>, <c>retrying</c> or <c>waiting</c>; <c>Error</c> says why.</summary>
public sealed record MassBanTargetResultDto(
    string TwitchUserId,
    string Status,
    int Attempts,
    string? Error,
    DateTime? NextAttemptAt
);

/// <summary>Whether this channel takes part in moderators' mass bans across their channels (off until the owner says so).</summary>
public sealed record MassBanOptInDto(bool Accepts);

/// <summary>A streamer's permission as recorded by the operator, for a channel that may never have joined the bot.</summary>
public sealed record ModeratorMassBanOptInDto(
    string BroadcasterId,
    string BroadcasterLogin,
    string Note,
    DateTime RecordedAt
);

/// <summary>Where the permission came from, in the operator's words ("asked in Discord 2026-10-06").</summary>
public sealed record ModeratorMassBanOptInRequest(string? Note);

/// <summary>One account: its numeric Twitch user id and the optional reason Twitch shows.</summary>
public sealed record MassBanTargetDto(string TwitchUserId, string? Reason);

/// <summary>The outcome per channel of a mass-ban request.</summary>
public sealed record MassBanResultDto(IReadOnlyList<MassBanChannelOutcomeDto> Channels);

/// <summary>
/// One channel: its login, the status (<c>banning</c>, <c>awaiting_approval</c>, <c>held_until_offline</c>,
/// <c>excluded</c> or <c>not_opted_in</c>) and how many accounts its batch holds (0 when it was skipped).
/// </summary>
public sealed record MassBanChannelOutcomeDto(string BroadcasterLogin, string Status, int Accounts);
