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

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>A test that says something only when <see cref="MigratedStore"/> runs on Postgres.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MigratedPostgresFactAttribute : FactAttribute
{
    public MigratedPostgresFactAttribute()
    {
        if (!MigratedStore.IsPostgres)
            Skip = "Set NNZ_TEST_PG_CONNECTION to a Postgres server to run this test.";
    }
}
