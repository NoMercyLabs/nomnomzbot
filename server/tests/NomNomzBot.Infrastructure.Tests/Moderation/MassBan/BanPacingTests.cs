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
using NomNomzBot.Infrastructure.Moderation.MassBan;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>Proves the mass-ban tick size follows the rate-limit headers and never leaves 1..default.</summary>
public sealed class BanPacingTests
{
    [Fact]
    public void Absent_headers_fall_back_to_the_default()
    {
        BanPacing.NextTickSize(null, null, 25).Should().Be(25);
    }

    [Fact]
    public void Low_remaining_keeps_a_ten_percent_reserve()
    {
        BanPacing.NextTickSize(20, 1_700_000_000L, 25).Should().Be(18);
    }

    [Fact]
    public void Exhausted_bucket_still_sends_one()
    {
        BanPacing.NextTickSize(0, 1_700_000_000L, 25).Should().Be(1);
    }

    [Fact]
    public void Plenty_remaining_is_capped_at_the_default()
    {
        BanPacing.NextTickSize(800, null, 25).Should().Be(25);
    }
}
