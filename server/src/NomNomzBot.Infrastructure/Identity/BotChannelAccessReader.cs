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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>The injectable face of <see cref="BotChannelAccessRules"/>.</summary>
public sealed class BotChannelAccessReader(IApplicationDbContext db) : IBotChannelAccessReader
{
    public Task<BotChannelAccess> ReadAsync(
        Guid channelId,
        CancellationToken cancellationToken = default
    ) => BotChannelAccessRules.ReadAsync(db, channelId, cancellationToken);
}
