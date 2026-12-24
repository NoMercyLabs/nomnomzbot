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

using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>Switches off the custom event feeds. Their settings stay, so one can go on again.</summary>
public sealed class CustomFeedsAccessPart(ICustomDataSourceService feeds) : IChannelAccessPart
{
    public Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct) =>
        ending.EndEachAsync(
            ChannelAccessParts.CustomFeeds,
            page => feeds.ListAsync(broadcasterId, page, ct),
            feed => feed.IsEnabled,
            async feed =>
                await feeds.UpdateAsync(broadcasterId, feed.Id, Guid.Empty, SwitchedOff(feed), ct)
        );

    /// <summary>The feed as it is, only off; a null secret keeps the stored one.</summary>
    private static UpsertCustomDataSourceRequest SwitchedOff(CustomDataSourceDto feed) =>
        new(
            feed.Name,
            feed.DisplayName,
            feed.SourceKind,
            feed.PresetKey,
            feed.EndpointUrl,
            AuthSecret: null,
            feed.FieldMap,
            feed.PollIntervalSeconds,
            IsEnabled: false
        );
}
