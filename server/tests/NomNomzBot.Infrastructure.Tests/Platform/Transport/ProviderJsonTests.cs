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
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Tests.Platform.Transport;

/// <summary>
/// Owner, 2026-12-03: "i want you to add more resiliency to the whole bot and prevent stupid failures like these
/// across all systems". Live, Spotify sent "progress_ms": null for a non-null int and the whole read threw. A
/// provider's null in a plain number or yes/no field must read as the default, never fail the whole reply.
/// </summary>
public sealed class ProviderJsonTests
{
    private sealed class Reply
    {
        public int Count { get; set; }
        public long Total { get; set; }
        public bool Live { get; set; }
        public double Ratio { get; set; }
        public int? Maybe { get; set; }
        public string Name { get; set; } = "";
    }

    [Fact]
    public void A_null_in_a_plain_value_field_reads_as_the_default_and_the_rest_still_reads()
    {
        const string json =
            """{"count":null,"total":null,"live":null,"ratio":null,"maybe":null,"name":"kept"}""";

        Reply? reply = JsonSerializer.Deserialize<Reply>(json, ProviderJson.Web);

        reply.Should().NotBeNull();
        reply.Count.Should().Be(0);
        reply.Total.Should().Be(0);
        reply.Live.Should().BeFalse();
        reply.Ratio.Should().Be(0);
        reply.Maybe.Should().BeNull();
        reply.Name.Should().Be("kept");
    }

    [Fact]
    public void Real_values_still_read_unchanged()
    {
        const string json =
            """{"count":42,"total":9000000000,"live":true,"ratio":0.5,"maybe":7,"name":"n"}""";

        Reply? reply = JsonSerializer.Deserialize<Reply>(json, ProviderJson.Web);

        reply.Should().NotBeNull();
        reply.Count.Should().Be(42);
        reply.Total.Should().Be(9_000_000_000);
        reply.Live.Should().BeTrue();
        reply.Ratio.Should().Be(0.5);
        reply.Maybe.Should().Be(7);
    }

    [Fact]
    public void The_shared_options_are_tolerant_when_copied_for_a_provider_with_its_own_naming()
    {
        JsonSerializerOptions snake = ProviderJson.Tolerant(
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            }
        );

        Reply? reply = JsonSerializer.Deserialize<Reply>("""{"count":null,"live":true}""", snake);

        reply.Should().NotBeNull();
        reply.Count.Should().Be(0);
        reply.Live.Should().BeTrue();
    }
}
