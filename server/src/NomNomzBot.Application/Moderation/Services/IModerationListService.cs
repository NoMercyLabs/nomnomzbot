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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>Which rows to read; without a <c>Pagination</c> every match comes in one page.</summary>
public sealed record ModerationListQuery(
    string? Search = null,
    PaginationParams? Pagination = null
);

/// <summary>
/// The channel's bans and blocked terms, searched and cut into pages. Twitch can only walk its whole list, so
/// opening a list reads Twitch and the next pages and searches use that read for a short time.
/// </summary>
public interface IModerationListService
{
    /// <summary>The permanent bans whose name, id, reason or moderator holds the search, newest first.</summary>
    Task<Result<PagedList<BannedUserDto>>> GetBansAsync(
        string broadcasterId,
        ModerationListQuery query,
        CancellationToken ct = default
    );

    /// <summary>The blocked terms that hold the search, read as the operator.</summary>
    Task<Result<PagedList<string>>> GetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        ModerationListQuery query,
        CancellationToken ct = default
    );

    /// <summary>Makes the next read of the bans ask Twitch again.</summary>
    Task ForgetBansAsync(string broadcasterId, CancellationToken ct = default);

    /// <summary>Makes the operator's next read of the blocked terms ask Twitch again.</summary>
    Task ForgetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken ct = default
    );
}
