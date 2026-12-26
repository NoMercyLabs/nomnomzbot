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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Access;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// The sweep's query as PostgreSQL gets it; no server is needed to translate it. SQLite takes the broken form
/// too, so only the PostgreSQL text can show the fault.
/// </summary>
public sealed class AdminAccessSweeperQueryTests
{
    [Fact]
    public void The_marks_query_holds_no_constant_id_that_PostgreSQL_reads_as_text()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=nomnomzbot;Username=postgres;Password=postgres")
            .Options;
        using AppDbContext db = new(options);

        string sql = AdminAccessSweeper
            .Marks(db, [Guid.CreateVersion7()], DateTime.UtcNow)
            .ToQueryString();

        sql.Should().Contain("UNION ALL").And.NotContain(Guid.Empty.ToString());
    }
}
