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

using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>Remembers who opened each database connection that is still open, to name a culprit.</summary>
internal sealed class OpenConnectionLedger : DbConnectionInterceptor
{
    private readonly ConcurrentDictionary<DbConnection, string> _open = new();

    public string Describe() =>
        $"{_open.Count} connection(s) still open:\n{string.Join("\n---\n", _open.Values)}";

    public override void ConnectionOpened(
        DbConnection connection,
        ConnectionEndEventData eventData
    ) => Note(connection);

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        Note(connection);
        return Task.CompletedTask;
    }

    public override void ConnectionClosed(
        DbConnection connection,
        ConnectionEndEventData eventData
    ) => _open.TryRemove(connection, out _);

    public override Task ConnectionClosedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData
    )
    {
        _open.TryRemove(connection, out _);
        return Task.CompletedTask;
    }

    private void Note(DbConnection connection) =>
        _open[connection] = string.Join(
            "\n",
            new StackTrace(fNeedFileInfo: true)
                .ToString()
                .Split('\n')
                .Where(line => line.Contains("NomNomz"))
        );
}
