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
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Vts.Dtos;
using NomNomzBot.Application.Vts.Services;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>Disconnects the apps on the streamer's own computer: OBS and VTube Studio.</summary>
public sealed class StreamAppsAccessPart(IObsConnectionService obs, IVtsConnectionService vts)
    : IChannelAccessPart
{
    public async Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct)
    {
        await ending.EndAsync(ChannelAccessParts.Obs, () => obs.DisconnectAsync(broadcasterId, ct));

        bool hadPermission = false;
        bool ended = await ending.EndAsync(
            ChannelAccessParts.VTubeStudio,
            async () =>
            {
                Result<VtsConnectionDto> stored = await vts.GetAsync(broadcasterId, ct);
                hadPermission = stored is { IsSuccess: true, Value.HasPluginToken: true };
                return await vts.DisconnectAsync(broadcasterId, ct);
            }
        );
        // VTube Studio keeps the plugin on its own list until the streamer removes it there.
        if (ended && hadPermission)
            ending.RemoveByHand(ChannelAccessParts.VTubeStudio);
    }
}
