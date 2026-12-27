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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Tests.Commands;

public sealed class VoiceListenerPresenceTests
{
    [Fact]
    public void A_listener_that_stops_reporting_reads_closed()
    {
        FakeTimeProvider clock = new();
        VoiceListenerPresence presence = new(clock);
        Guid channel = Guid.NewGuid();
        Guid other = Guid.NewGuid();

        presence.Seen(channel);
        clock.Advance(TimeSpan.FromSeconds(60));

        presence.IsOpen(channel).Should().BeTrue();
        presence.IsOpen(other).Should().BeFalse();

        clock.Advance(TimeSpan.FromSeconds(31));

        presence.IsOpen(channel).Should().BeFalse();
    }
}
