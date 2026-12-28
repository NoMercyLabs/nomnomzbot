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

/// <summary>
/// The accounts a shared ban list or a network nuke restricted in one channel (WP-DOC-222). The reason of the
/// moderator who asked never leaves their own channel, so it is not here.
/// </summary>
public interface ISharedRestrictionService
{
    /// <summary>The accounts that are restricted now, newest first; the ones without a moment come last.</summary>
    Task<Result<PagedList<SharedRestrictionDto>>> ListAsync(
        Guid channelId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>
    /// Lifts one of them on Twitch in the operator's name, and remembers it, so no later list restricts the account
    /// here again. When Twitch refuses, nothing changes.
    /// </summary>
    Task<Result> LiftAsync(
        Guid channelId,
        Guid operatorUserId,
        string twitchUserId,
        CancellationToken ct = default
    );
}
