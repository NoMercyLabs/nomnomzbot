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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Infrastructure.Vts;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Vts;

/// <summary>Proves the request payloads <see cref="VtsControlService"/> hands to the transport.</summary>
public sealed class VtsControlServiceTests
{
    [Fact]
    public async Task A_tint_for_one_tag_matches_the_tag_and_not_a_name()
    {
        Guid channel = Guid.CreateVersion7();
        string? sent = null;
        IVtsTransport transport = Substitute.For<IVtsTransport>();
        transport
            .RequestAsync(
                channel,
                "ColorTintRequest",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                sent = ci.ArgAt<string>(2);
                return Result.Success("{}");
            });
        VtsControlService control = new(transport);

        await control.ColorTintAsync(channel, new(255, 0, 0, MatchArtMeshTag: "hair"));

        JsonElement matcher = JsonDocument.Parse(sent!).RootElement.GetProperty("artMeshMatcher");
        matcher.GetProperty("tagExact")[0].GetString().Should().Be("hair");
        matcher.TryGetProperty("nameContains", out _).Should().BeFalse();
    }
}
