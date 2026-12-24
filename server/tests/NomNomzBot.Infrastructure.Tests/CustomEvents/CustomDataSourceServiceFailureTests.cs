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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Infrastructure.CustomEvents;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>What the feed page learns about a feed that failed or stopped, and how turning it on starts fresh.</summary>
public sealed class CustomDataSourceServiceFailureTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();
    private static readonly DateTime StoppedAt = new(2026, 6, 22, 12, 0, 0, DateTimeKind.Utc);

    private static CustomDataSource SeedStopped(CustomDataSourceServiceTestDbContext db)
    {
        CustomDataSource source = CustomDataSourceServiceSearchTests.Seed(
            db,
            Broadcaster,
            "sensor",
            "Sensor"
        );
        source.SourceKind = "socket";
        source.IsEnabled = false;
        source.LastError = "HTTP 500 from the endpoint.";
        source.ConsecutiveFailureCount = 20;
        source.DisabledAt = StoppedAt;
        source.DisabledReason = "Too many consecutive fetch failures.";
        return source;
    }

    private static UpsertCustomDataSourceRequest Request(bool isEnabled) =>
        new(
            Name: "sensor",
            DisplayName: "Sensor",
            SourceKind: "socket",
            PresetKey: null,
            EndpointUrl: null,
            AuthSecret: null,
            FieldMap: new Dictionary<string, string>(),
            PollIntervalSeconds: null,
            IsEnabled: isEnabled
        );

    [Fact]
    public async Task Turning_a_stopped_feed_on_again_gives_it_a_fresh_start()
    {
        await using CustomDataSourceServiceTestDbContext db =
            CustomDataSourceServiceTestDbContext.New();
        CustomDataSource source = SeedStopped(db);
        await db.SaveChangesAsync();

        Result<CustomDataSourceDto> result = await CustomDataSourceServiceSearchTests
            .Build(db)
            .UpdateAsync(Broadcaster, source.Id, Guid.CreateVersion7(), Request(isEnabled: true));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        source.IsEnabled.Should().BeTrue();
        source.ConsecutiveFailureCount.Should().Be(0);
        source.LastError.Should().BeNull();
        source.DisabledAt.Should().BeNull();
        source.DisabledReason.Should().BeNull();
        source.NextRetryAt.Should().BeNull();
    }

    [Fact]
    public async Task Editing_a_stopped_feed_that_stays_off_keeps_why_it_stopped()
    {
        await using CustomDataSourceServiceTestDbContext db =
            CustomDataSourceServiceTestDbContext.New();
        CustomDataSource source = SeedStopped(db);
        await db.SaveChangesAsync();

        Result<CustomDataSourceDto> result = await CustomDataSourceServiceSearchTests
            .Build(db)
            .UpdateAsync(Broadcaster, source.Id, Guid.CreateVersion7(), Request(isEnabled: false));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        source.LastError.Should().Be("HTTP 500 from the endpoint.");
        source.DisabledAt.Should().Be(StoppedAt);
    }
}
