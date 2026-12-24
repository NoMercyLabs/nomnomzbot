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
using NomNomzBot.Application.Supporters.Dtos;
using NomNomzBot.Application.Supporters.Services;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>
/// Disconnects every supporter source. None of these services can be told, so the streamer removes the
/// webhook or key there.
/// </summary>
public sealed class SupporterSourcesAccessPart(ISupporterConnectionService supporters)
    : IChannelAccessPart
{
    public async Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct)
    {
        IReadOnlyList<SupporterConnectionDto> sources = [];
        await ending.EndAsync(
            ChannelAccessParts.SupporterSources,
            async () =>
            {
                Result<IReadOnlyList<SupporterConnectionDto>> listed = await supporters.ListAsync(
                    broadcasterId,
                    ct
                );
                if (listed.IsSuccess)
                    sources = listed.Value;
                return listed;
            }
        );
        foreach (string source in sources.Select(source => source.SourceKey))
        {
            bool ended = await ending.EndAsync(
                source,
                () => supporters.DeleteAsync(broadcasterId, Guid.Empty, source, ct)
            );
            if (!ended)
                continue;
            ending.RemoveByHand(source);
            ending.Disconnected(source);
        }
    }
}
