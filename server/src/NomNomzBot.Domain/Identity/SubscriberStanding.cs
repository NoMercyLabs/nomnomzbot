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

using System.Linq.Expressions;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Domain.Identity;

/// <summary>
/// Who counts as a subscriber from their stored standing: the subscriber standing itself (the tier can be
/// unknown), or a stored sub tier (a VIP can also subscribe).
/// </summary>
public static class SubscriberStanding
{
    /// <summary>The rule in a form the database can run.</summary>
    public static readonly Expression<Func<ChannelCommunityStanding, bool>> Rule = standing =>
        standing.Standing == CommunityStanding.Subscriber
        || !string.IsNullOrEmpty(standing.SubTier);

    private static readonly Func<ChannelCommunityStanding, bool> Matches = Rule.Compile();

    public static bool IsSubscriber(ChannelCommunityStanding? standing) =>
        standing is not null && Matches(standing);
}
