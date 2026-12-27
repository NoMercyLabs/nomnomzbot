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
using NomNomzBot.Infrastructure.Platform.Http;

namespace NomNomzBot.Infrastructure.Tests.Platform.Http;

public sealed class KlipyPagesTests
{
    [Theory]
    [InlineData("klipy.com", true)]
    [InlineData("www.klipy.com", true)]
    [InlineData("KLIPY.COM", true)]
    [InlineData("static2.klipy.com", false)]
    [InlineData("tenor.com", false)]
    public void Only_the_page_host_and_its_www_form_count(string host, bool expected) =>
        KlipyPages.IsPageHost(host).Should().Be(expected);
}
