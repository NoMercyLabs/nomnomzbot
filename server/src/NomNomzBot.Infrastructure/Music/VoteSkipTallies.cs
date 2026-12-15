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

using System.Collections.Concurrent;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>One <see cref="VoteSkipTally"/> per channel, so each broadcaster counts its own skip votes.</summary>
public sealed class VoteSkipTallies
{
    private readonly ConcurrentDictionary<Guid, VoteSkipTally> _byChannel = new();

    public VoteSkipTally For(Guid broadcasterId) =>
        _byChannel.GetOrAdd(broadcasterId, _ => new VoteSkipTally());
}
