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

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>
/// One kind of link or key of a channel that the kill switch ends, through the service that owns it. A new
/// kind of link gets its own part; the parts run in any order.
/// </summary>
public interface IChannelAccessPart
{
    Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct);
}
