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

namespace NomNomzBot.Application.CustomEvents.Services;

/// <summary>What a socket provider expects the listener to say, and which of its messages carry data.</summary>
/// <param name="OpeningMessage">Sent once after every connect. <c>{value}</c> stands for the address value.</param>
/// <param name="Heartbeat">Sent over and over while the connection is open.</param>
/// <param name="AddressParameter">The query name in the feed's address whose value fills <c>{value}</c>.</param>
/// <param name="DataPath">A JSONPath every data message has; a message without it is not ingested.</param>
public sealed record CustomDataSocketProtocol(
    string? OpeningMessage = null,
    CustomDataSocketHeartbeat? Heartbeat = null,
    string? AddressParameter = null,
    string? DataPath = null
);
