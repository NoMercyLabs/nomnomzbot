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
/// Takes a whole shared ban list back, in every channel it reached (WP-DOC-221). Only what the list itself did is
/// lifted: an account that was banned or restricted before the list, or by someone else since, stays that way.
/// </summary>
public interface IMassBanTakeBackService
{
    /// <summary>
    /// Stops what the list did not do yet and queues the rest to be lifted. Any batch of the list names it. Only the
    /// moderator who started the list can take it back. A second call tries the accounts Twitch refused again.
    /// </summary>
    Task<Result<MassBanTakeBackDto>> RequestAsync(
        Guid operatorUserId,
        Guid batchId,
        CancellationToken ct = default
    );

    /// <summary>Lifts at most <paramref name="maxAccounts"/> queued accounts; returns how many were handled.</summary>
    Task<int> RunAsync(int maxAccounts, CancellationToken ct = default);
}
