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

    [Theory]
    [InlineData("HTTP 503 from the endpoint.", "http_status", 503)]
    [InlineData("Response body exceeded the 65536 byte cap.", "too_large", null)]
    [InlineData("The address did not answer in time.", "timeout", null)]
    [InlineData("The address could not be reached.", "unreachable", null)]
    [InlineData("The feed has no usable address.", "no_address", null)]
    [InlineData(
        "The host 'api.example.com' is not switched on in the approved hosts list.",
        "not_allowed",
        null
    )]
    [InlineData("HTTP from the endpoint.", "other", null)]
    [InlineData("https://api.example.com/heart?token=s3cret refused", "other", null)]
    public async Task The_answer_names_the_kind_of_error_and_never_the_stored_text(
        string stored,
        string kind,
        int? httpStatus
    )
    {
        await using CustomDataSourceServiceTestDbContext db =
            CustomDataSourceServiceTestDbContext.New();
        CustomDataSource source = SeedStopped(db);
        source.LastError = stored;
        await db.SaveChangesAsync();

        Result<CustomDataSourceDto> result = await CustomDataSourceServiceSearchTests
            .Build(db)
            .GetAsync(Broadcaster, source.Id);

        result.Value.LastError.Should().Be(new CustomDataSourceErrorDto(kind, httpStatus));
        result.Value.StoppedAt.Should().Be(StoppedAt);
        result.Value.ToString().Should().NotContain("s3cret");
    }

    [Fact]
    public async Task A_feed_that_works_has_no_error_and_did_not_stop()
    {
        await using CustomDataSourceServiceTestDbContext db =
            CustomDataSourceServiceTestDbContext.New();
        CustomDataSource source = SeedStopped(db);
        source.IsEnabled = true;
        source.LastError = null;
        await db.SaveChangesAsync();

        Result<CustomDataSourceDto> result = await CustomDataSourceServiceSearchTests
            .Build(db)
            .GetAsync(Broadcaster, source.Id);

        result.Value.LastError.Should().BeNull();
        result.Value.StoppedAt.Should().BeNull();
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
