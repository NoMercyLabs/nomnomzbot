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

using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>
/// The fixed list of calls the bot may make to Twitch's web API, each with its full query text and the answer
/// shape it expects. Shapes come from public schema dumps and are not confirmed live (result-cht06.md).
/// </summary>
public static class TwitchWebCatalogue
{
    private static readonly TwitchWebOperationDefinition ReadBadgeChoice = new(
        TwitchWebOperation.ReadBadgeChoice,
        TwitchWebCapabilities.WornBadge,
        """
        query NomNomzReadBadgeChoice($channelID: ID!) {
          user(id: $channelID) {
            self {
              availableBadges { setID version title imageURL(size: DOUBLE) }
              selectedBadge { setID version }
            }
          }
        }
        """,
        [
            "user.self.availableBadges[].setID",
            "user.self.availableBadges[].version",
            "user.self.availableBadges[].title",
            "user.self.availableBadges[].imageURL",
            "user.self.selectedBadge",
        ],
        GuardedByBrowserCheck: false
    );

    private static readonly TwitchWebOperationDefinition SelectBadge = new(
        TwitchWebOperation.SelectBadge,
        TwitchWebCapabilities.WornBadge,
        """
        mutation NomNomzSelectBadge($channelID: ID!, $badgeSetID: ID!, $badgeSetVersion: String!) {
          selectChannelBadge(
            input: { channelID: $channelID, badgeSetID: $badgeSetID, badgeSetVersion: $badgeSetVersion }
          ) {
            __typename
          }
        }
        """,
        ["selectChannelBadge"],
        GuardedByBrowserCheck: false
    );

    public static readonly IReadOnlyDictionary<
        TwitchWebOperation,
        TwitchWebOperationDefinition
    > Operations = new Dictionary<TwitchWebOperation, TwitchWebOperationDefinition>
    {
        [TwitchWebOperation.ReadBadgeChoice] = ReadBadgeChoice,
        [TwitchWebOperation.SelectBadge] = SelectBadge,
    };

    /// <summary>The small read-only call that proves each capability works again.</summary>
    public static readonly IReadOnlyDictionary<string, TwitchWebOperation> Probes = new Dictionary<
        string,
        TwitchWebOperation
    >(StringComparer.Ordinal)
    {
        [TwitchWebCapabilities.WornBadge] = TwitchWebOperation.ReadBadgeChoice,
    };
}
