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

namespace NomNomzBot.Application.AdScheduler;

/// <summary>Reads and saves a channel's ad scheduler policy.</summary>
public interface IAdSchedulerPolicyService
{
    /// <summary>The policy and what the scheduler sees. A channel with no row is off, with the default values.</summary>
    Task<AdSchedulerStatusDto> GetAsync(Guid broadcasterId, CancellationToken cancellationToken);

    /// <summary>Validates and saves the policy. A save clears a blocking Twitch error so the scheduler tries again.</summary>
    Task<Result<AdSchedulerStatusDto>> UpdateAsync(
        Guid broadcasterId,
        AdSchedulerSettingsDto settings,
        CancellationToken cancellationToken
    );
}
