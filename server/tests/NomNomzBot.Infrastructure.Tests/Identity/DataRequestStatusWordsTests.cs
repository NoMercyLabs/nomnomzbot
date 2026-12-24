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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A person and an operator both read the state of a data request in words. Every status the server can write
/// has a label on both pages in every language, and no label is left for a status nobody writes.
/// </summary>
public sealed class DataRequestStatusWordsTests
{
    // The admin filter files its "every status" option in the same block.
    private const string EveryStatusOption = "all";

    private static readonly string[] WrittenStatuses =
    [
        .. typeof(ErasureRequestStatus)
            .GetFields()
            .Select(status => status.GetRawConstantValue())
            .OfType<string>(),
    ];

    [Fact]
    public void The_written_statuses_are_read_from_the_server()
    {
        WrittenStatuses.Should().BeEquivalentTo("running", "completed", "failed");
    }

    [Theory]
    [InlineData("en")]
    [InlineData("nl")]
    public void The_your_data_page_labels_exactly_the_written_statuses(string language)
    {
        using JsonDocument words = DashboardWords.Read(
            "views",
            "dashboard",
            "settings",
            "your-data",
            "i18n",
            $"{language}.json"
        );

        LabeledStatuses(words, "dashboard.settings.yourData.requests.status")
            .Should()
            .BeEquivalentTo(WrittenStatuses);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("nl")]
    public void The_admin_page_labels_exactly_the_written_statuses(string language)
    {
        using JsonDocument words = DashboardWords.Read(
            "views",
            "dashboard",
            "admin",
            "i18n",
            $"{language}.json"
        );

        LabeledStatuses(words, "dashboard.admin.dataRequests.status")
            .Should()
            .BeEquivalentTo([EveryStatusOption, .. WrittenStatuses]);
    }

    private static List<string> LabeledStatuses(JsonDocument words, string block)
    {
        JsonElement labels = block
            .Split('.')
            .Aggregate(words.RootElement, (current, part) => current.GetProperty(part));
        return labels
            .EnumerateObject()
            .Where(label => DashboardWords.At(labels, label.Name) is not null)
            .Select(label => label.Name)
            .ToList();
    }
}
