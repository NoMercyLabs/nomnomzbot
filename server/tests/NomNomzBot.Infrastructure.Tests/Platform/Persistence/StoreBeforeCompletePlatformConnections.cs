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

/// <summary>The schema right before the migration that completes the platform connections.</summary>
public sealed class StoreBeforeCompletePlatformConnections : IDisposable
{
    public const string Migration = "CompletePlatformConnections";

    internal MigratedStore Store { get; } = new(Migration);

    public void Dispose() => Store.Dispose();
}
