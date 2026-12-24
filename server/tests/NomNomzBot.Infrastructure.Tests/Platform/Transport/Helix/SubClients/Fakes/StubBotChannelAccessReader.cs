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

using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients.Fakes;

/// <summary>A fixed <see cref="IBotChannelAccessReader"/>: every channel is welcome, or every channel is silenced.</summary>
public sealed class StubBotChannelAccessReader(bool silenced = false) : IBotChannelAccessReader
{
    public Task<BotChannelAccess> ReadAsync(
        Guid channelId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(new BotChannelAccess(silenced, null, silenced));
}
