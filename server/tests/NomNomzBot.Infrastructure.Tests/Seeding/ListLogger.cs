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

using Microsoft.Extensions.Logging;

namespace NomNomzBot.Infrastructure.Tests.Seeding;

/// <summary>
/// A minimal in-memory <see cref="ILogger{T}"/> that records every emitted entry, so a test can assert a seed
/// handler actually logged (e.g. an Error on a caught sync failure) rather than swallowing it silently. A logged
/// exception's type and message are appended, so a failing assertion that prints the entries names the cause.
/// </summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable BeginScope<TState>(TState state)
        where TState : notnull => NullScope.Instance;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    )
    {
        string message = (exception is null) switch
        {
            true => formatter(state, exception),
            false =>
                $"{formatter(state, exception)} | {exception.GetType().Name}: {exception.Message}",
        };
        // A background service logs from its own thread while the test's thread logs too.
        lock (Entries)
            Entries.Add((logLevel, message));
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose() { }
    }
}
