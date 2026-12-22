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

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>
/// The first web-API capability: the channel owner chooses the badge they wear in their chat. The official
/// API has no call for this.
/// </summary>
public interface ITwitchBadgeChoiceService
{
    Task<Result<TwitchBadgeChoiceDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    Task<Result<TwitchBadgeChoiceDto>> SelectAsync(
        Guid broadcasterId,
        SelectTwitchBadgeDto choice,
        CancellationToken cancellationToken = default
    );
}
