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

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Phase R1 of the capability research: one raw list per surface, read from the built application and
/// written to the folder named by <c>NNZ_CAPABILITY_RAW_DIR</c>. Each test returns early when the variable is
/// not set, so a normal run never writes files.
/// </summary>
public sealed class CapabilityRawExtractTests
{
    [Theory]
    [InlineData("rest")]
    [InlineData("hubs")]
    [InlineData("events")]
    [InlineData("actions")]
    [InlineData("conditions-triggers")]
    [InlineData("option-providers")]
    [InlineData("helpers")]
    [InlineData("builtin-commands")]
    [InlineData("script-grants")]
    [InlineData("webhooks-eventsub")]
    public async Task List_is_extracted_and_its_count_is_proven(string name)
    {
        if (CapabilityDump.Directory is null)
            return;

        RawList list = await CapabilityLists.GetAsync(name);

        list.Entries.Should().NotBeEmpty($"the {name} surface exists in the product");
        (list.CountsAgree || list.Explanation.Length > 0)
            .Should()
            .BeTrue(
                $"a count difference ({list.Count} vs {list.SecondCount}) needs a written reason"
            );
        CapabilityDump.Write(list.File, list.Entries);
    }

    [Fact]
    public void Rest_differences_against_the_openapi_snapshot_are_written()
    {
        if (CapabilityDump.Directory is null)
            return;

        OpenApiComparison.Result result = OpenApiComparison.Compare();

        result.RestCount.Should().BeGreaterThan(0);
        result.OpenApiCount.Should().BeGreaterThan(0);
        CapabilityDump.Write("rest-vs-openapi.json", result);
    }

    [Fact]
    public async Task Counts_ledger_lists_every_list_with_its_second_method()
    {
        if (CapabilityDump.Directory is null)
            return;

        IReadOnlyList<RawList> lists = await CapabilityLists.AllAsync();
        OpenApiComparison.Result openApi = OpenApiComparison.Compare();

        lists.Should().HaveCount(10);
        lists
            .Where(l => !l.CountsAgree)
            .Should()
            .OnlyContain(l => l.Explanation.Length > 0, "every difference is explained");
        CapabilityDump.Write(
            "counts.json",
            new
            {
                Lists = lists.Select(l => new
                {
                    l.Name,
                    l.File,
                    l.Count,
                    l.SecondMethod,
                    l.SecondCount,
                    Agree = l.CountsAgree,
                    l.Explanation,
                }),
                RestVsOpenApi = new
                {
                    openApi.RestCount,
                    openApi.OpenApiCount,
                    OnlyInRest = openApi.OnlyInRest.Count,
                    OnlyInOpenApi = openApi.OnlyInOpenApi.Count,
                },
            }
        );
    }
}
