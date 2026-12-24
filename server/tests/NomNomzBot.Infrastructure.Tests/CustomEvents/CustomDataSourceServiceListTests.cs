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
using NomNomzBot.Infrastructure.CustomEvents;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>The feed list reports its real page, page size and total, so a reader knows when to stop.</summary>
public sealed class CustomDataSourceServiceListTests
{
    [Theory]
    [InlineData(0, 1, 0, false)]
    [InlineData(3, 1, 2, true)]
    [InlineData(3, 2, 1, false)]
    public async Task ListAsync_reports_the_real_page_and_total(
        int feeds,
        int page,
        int itemsOnPage,
        bool hasNextPage
    )
    {
        Guid broadcaster = Guid.CreateVersion7();
        await using CustomDataSourceServiceTestDbContext db =
            CustomDataSourceServiceTestDbContext.New();
        for (int i = 0; i < feeds; i++)
            CustomDataSourceServiceSearchTests.Seed(db, broadcaster, $"feed{i}", $"Feed {i}");
        await db.SaveChangesAsync();
        CustomDataSourceService service = CustomDataSourceServiceSearchTests.Build(db);

        Result<PagedList<CustomDataSourceDto>> result = await service.ListAsync(
            broadcaster,
            new(page, 2)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Should().HaveCount(itemsOnPage);
        result.Value.Page.Should().Be(page);
        result.Value.PageSize.Should().Be(2);
        result.Value.TotalCount.Should().Be(feeds);
        result.Value.HasNextPage.Should().Be(hasNextPage);
    }
}
