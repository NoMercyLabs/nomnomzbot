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
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Vts.Transport;

/// <summary>One VTube Studio per streamer: a request from a linked channel goes to that of the main channel.</summary>
public sealed class MainChannelVtsTransport(IVtsTransport inner, MainChannelLookup mainChannel)
    : IVtsTransport
{
    public async Task<Result<string>> RequestAsync(
        Guid broadcasterId,
        string requestType,
        string? dataJson,
        CancellationToken ct = default
    ) =>
        await inner.RequestAsync(
            await mainChannel.OfAsync(broadcasterId, ct),
            requestType,
            dataJson,
            ct
        );
}
