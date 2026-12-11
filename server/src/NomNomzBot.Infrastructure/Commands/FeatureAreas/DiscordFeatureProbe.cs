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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>A Discord server is linked to the channel with an active link.</summary>
public sealed class DiscordFeatureProbe(IDiscordGuildService guilds) : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.Discord;

    public async Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<DiscordGuildConnectionDto>> result = await guilds.GetConnectionsAsync(
            broadcasterId,
            ct
        );
        if (result.IsFailure || result.Value.Any(c => c.IsLinkActive))
            return FeatureAreaStatus.Active;

        return FeatureAreaStatus.Inactive("No Discord server is linked.");
    }
}
