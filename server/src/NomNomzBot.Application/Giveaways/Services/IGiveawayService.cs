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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;

namespace NomNomzBot.Application.Giveaways.Services;

/// <summary>
/// The giveaway campaign lifecycle (giveaways.md §3.1): CRUD, open/close (one active giveaway per
/// channel — D2), viewer entry (eligibility + dedupe + entry cost + sub-luck tickets), the weighted
/// CSPRNG draw with per-prize-mode fulfillment, and append-only winner history with re-roll.
/// </summary>
public interface IGiveawayService
{
    Task<Result<GiveawayDto>> CreateAsync(
        Guid broadcasterId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    );

    /// <summary>Draft/closed only — an open or drawn giveaway's config is frozen.</summary>
    Task<Result<GiveawayDto>> UpdateAsync(
        Guid broadcasterId,
        Guid giveawayId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    );

    Task<Result> DeleteAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);

    Task<Result<PagedList<GiveawayDto>>> ListAsync(
        Guid broadcasterId,
        GiveawayFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    Task<Result<GiveawayDto>> GetAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    );

    /// <summary>Opens for entries — fails <c>GIVEAWAY_ALREADY_ACTIVE</c> when another giveaway is open or
    /// closed-but-undrawn (D2); publishes <c>GiveawayOpenedEvent</c> (the keyword listener arms off it).</summary>
    Task<Result<GiveawayDto>> OpenAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    );

    /// <summary>Stops accepting entries; the giveaway stays drawable.</summary>
    Task<Result<GiveawayDto>> CloseAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    );

    /// <summary>A viewer joins (keyword listener or the <c>enter_giveaway</c> action): eligibility (D3),
    /// unique-entry dedupe + <c>MaxEntriesPerUser</c>, the <c>spend_giveaway</c> entry-cost debit
    /// (<c>INSUFFICIENT_FUNDS</c> when broke), and the weighted <c>TicketCount</c> (D4). The entry is stored
    /// with the viewer's Twitch account, or their primary account when they have none.</summary>
    Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        CancellationToken ct = default
    );

    /// <summary>The same entry, stored with the <paramref name="account"/> the viewer entered from.</summary>
    Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        EntrantAccount account,
        CancellationToken ct = default
    );

    /// <summary>The entrants so far, newest first, paginated — lets a broadcaster inspect who's entered
    /// before drawing (keyword-mode entries only; <c>active_viewers</c> giveaways have no entry rows).</summary>
    Task<Result<PagedList<GiveawayEntryDto>>> GetEntriesAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>Draws <c>WinnerCount</c> DISTINCT winners with a CSPRNG over the ticket-weighted pool
    /// (entries, or the eligible active-viewer set), never the broadcaster (mods iff excluded), fulfills
    /// per <c>PrizeMode</c> (§4), appends winner rows, and publishes <c>GiveawayDrawnEvent</c> — one
    /// <c>IUnitOfWork</c> transaction.</summary>
    Task<Result<IReadOnlyList<GiveawayWinnerDto>>> DrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    );

    /// <summary>Replaces one winner: marks it <c>redrawn</c>, draws a replacement excluding ALL prior
    /// winners, and re-runs fulfillment for the replacement.</summary>
    Task<Result<GiveawayWinnerDto>> RedrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid winnerId,
        CancellationToken ct = default
    );

    Task<Result<PagedList<GiveawayWinnerDto>>> GetWinnersAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this giveaway (S-CONSEQ). <c>GiveawayEntry</c> and
    /// <c>GiveawayWinner</c> both carry <c>GiveawayId</c>, so the entrants and drawn winners that vanish are an
    /// exhaustive FK count. Returns a failure when the giveaway does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    );
}
