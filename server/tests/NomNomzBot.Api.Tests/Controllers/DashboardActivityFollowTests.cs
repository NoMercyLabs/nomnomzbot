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

using FluentAssertions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>A viewer with no local user row follows once in the feed, however often the follow was delivered.</summary>
public sealed class DashboardActivityFollowTests
{
    private static ChannelEvent Follow(string id, string twitchId) =>
        new()
        {
            Id = id,
            ChannelId = Guid.NewGuid(),
            Type = "channel.follow",
            Data = $"{{\"user.id\":\"{twitchId}\"}}",
        };

    [Fact]
    public void A_second_follow_of_an_unknown_viewer_is_left_out()
    {
        List<ChannelEvent> rows = [Follow("newest", "42"), Follow("older", "42"), Follow("x", "7")];

        List<ChannelEvent> feed = DashboardController.CollapseRepeatFollows(rows, 20);

        feed.Select(e => e.Id).Should().Equal("newest", "x");
    }
}
