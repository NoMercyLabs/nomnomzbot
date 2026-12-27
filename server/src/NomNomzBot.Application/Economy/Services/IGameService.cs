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
using NomNomzBot.Application.DTOs.Economy;

namespace NomNomzBot.Application.Economy.Services;

/// <summary>
/// Mini-games + fun-money gambling (economy.md §3.5). The bet currency cannot be bought or cashed out, so this
/// is NOT regulated gambling — the 18+ gate is an OPTIONAL, off-by-default per-game streamer toggle, engaged only
/// when <c>Requires18Plus=true</c>.
/// </summary>
public interface IGameService
{
    Task<Result<IReadOnlyList<GameConfigDto>>> ListGamesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Upserts a game config by <c>(BroadcasterId, GameType)</c>; validates odds + bet bounds; gambling games default disabled.</summary>
    Task<Result<GameConfigDto>> UpsertGameAsync(
        Guid broadcasterId,
        UpsertGameConfigRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Puts one built-in game's settings back on the platform defaults (odds, payout, bet limits, cooldown floor,
    /// permission, 18+ gate off, no custom knobs) and keeps whether it is on or off. <c>NOT_FOUND</c> when the
    /// channel has no config for <paramref name="gameType"/> or the game has no platform default.
    /// </summary>
    Task<Result<GameConfigDto>> ResetGameAsync(
        Guid broadcasterId,
        string gameType,
        CancellationToken ct = default
    );

    /// <summary>
    /// Settles one play: loads the config (<c>GAMBLING_DISABLED</c> if disabled); when (and only when)
    /// <c>Requires18Plus</c>, verifies the 18+ gate (<c>AGE_CONSENT_REQUIRED</c>); checks the permission floor,
    /// bet range (<c>BET_OUT_OF_RANGE</c>), that a win can be paid (<c>GAME_CANNOT_PAY</c> for a live game or a
    /// game without odds, <c>MAX_BALANCE_EXCEEDED</c> for a full wallet), and cooldown (<c>ON_COOLDOWN</c>); debits the bet
    /// (<c>INSUFFICIENT_FUNDS</c> bubbles), rolls the outcome with a CSPRNG, credits any payout, records the
    /// play, and publishes the event.
    /// </summary>
    Task<Result<GamePlayResultDto>> PlayAsync(
        Guid broadcasterId,
        PlayGameRequest request,
        CancellationToken ct = default
    );

    Task<Result<PagedList<GamePlayDto>>> GetGameHistoryAsync(
        Guid broadcasterId,
        GameHistoryFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    // ── Live games delta (live-games.md §3.3) — the engine never touches the ledger itself ──

    /// <summary>
    /// Whether this viewer may join a live round under the streamer's limits: who can play, the cooldown and
    /// the plays per stream, the same three <see cref="PlayAsync"/> applies. Moves no currency, so a free
    /// game asks it too.
    /// </summary>
    Task<Result> CheckLiveGameJoinAsync(
        Guid broadcasterId,
        LiveGameJoinCheck check,
        CancellationToken ct = default
    );

    /// <summary>
    /// Debits one joiner's entry fee (<c>spend_game</c>, <c>SourceType=live_game</c>,
    /// <c>SourceId=sessionId</c>). Applies the 18+ gate when the config demands it; <c>INSUFFICIENT_FUNDS</c>
    /// and frozen-account failures bubble so the engine can skip the joiner.
    /// </summary>
    Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(
        Guid broadcasterId,
        LiveGameStakeCommand command,
        CancellationToken ct = default
    );

    /// <summary>
    /// Settles a resolved session: per award, credits any payout (<c>earn_game</c>, tagged to the session)
    /// and appends a <c>GamePlay</c> row with <c>GameSessionId</c> set, publishing <c>GamePlayedEvent</c> per
    /// row. Idempotent per participant — awards whose user already has a <c>GamePlay</c> row for the session
    /// are skipped, so a crashed settlement re-runs exactly-once per award. (Each ledger post is atomic on
    /// its own — the economy core's documented pattern, same as <see cref="PlayAsync"/>.)
    /// </summary>
    Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(
        Guid broadcasterId,
        LiveGameSettlement settlement,
        CancellationToken ct = default
    );

    /// <summary>
    /// Reverses every un-settled entry-fee debit of the session (<c>refund_game</c>,
    /// <c>RelatedEntryId</c> → the original debit's position). Idempotent: already-refunded debits and
    /// participants who settled (have a <c>GamePlay</c> row) are skipped — the cancel/startup-sweep primitive.
    /// </summary>
    Task<Result> RefundLiveGameAsync(
        Guid broadcasterId,
        Guid sessionId,
        CancellationToken ct = default
    );
}
