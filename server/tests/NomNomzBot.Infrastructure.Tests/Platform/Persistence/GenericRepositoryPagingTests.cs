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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>The shared repository page reports its real page, page size and total.</summary>
public sealed class GenericRepositoryPagingTests
{
    [Fact]
    public async Task GetPagedAsync_with_no_rows_has_no_next_page()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        await using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options
        );
        await db.Database.EnsureCreatedAsync();

        PagedList<User> users = await new UserRepository(db).GetPagedAsync(new(1, 2));

        users.Page.Should().Be(1);
        users.PageSize.Should().Be(2);
        users.TotalCount.Should().Be(0);
        users.HasNextPage.Should().BeFalse();
    }
}
