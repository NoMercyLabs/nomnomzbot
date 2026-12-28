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

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// A scripted transport: an open socket that yields each message a test sends until the line breaks, closes or the
/// runner is canceled. The runner asks for the next message only after it handled the last one, so
/// <see cref="HandledAsync"/> gives tests a race-free point to assert the consequences.
/// </summary>
internal sealed class ScriptedSocketSource : ICustomDataSocketFrameSource
{
    private readonly SemaphoreSlim _connected = new(0);
    private readonly SemaphoreSlim _handled = new(0);
    private Channel<string?> _line = Channel.CreateUnbounded<string?>();
    private int _openConnections;
    private int _refusals;
    private int _unanswered;

    public List<Uri> ConnectedEndpoints { get; } = [];
    public int OpenConnections => Volatile.Read(ref _openConnections);

    public void Send(string? message) => _line.Writer.TryWrite(message);

    public void Refuse(int attempts) => Volatile.Write(ref _refusals, attempts);

    /// <summary>The next attempts reach a server that takes the connection and then stays silent.</summary>
    public void LeaveUnanswered(int attempts) => Volatile.Write(ref _unanswered, attempts);

    public void Break() => End(new IOException("The remote party closed the line."));

    public void Close() => End(fault: null);

    /// <summary>What the runner logged, told when a wait runs out: it swallows its faults and tries again later.</summary>
    public Func<string> RunnerLog { get; init; } = () => "";

    public Task<bool> ConnectedAsync() => SeenAsync(_connected, "a connection");

    public Task<bool> ConnectedAsync(TimeSpan within) => _connected.WaitAsync(within);

    public Task<bool> HandledAsync() => SeenAsync(_handled, "a handled message");

    private async Task<bool> SeenAsync(SemaphoreSlim signal, string awaited)
    {
        if (await signal.WaitAsync(SocketFeedRig.HangGuard))
            return true;
        throw new TimeoutException(
            $"Waited for {awaited}, not seen within {SocketFeedRig.HangGuard}. Connections: {ConnectedEndpoints.Count}. "
                + $"Work waiting for a thread: {ThreadPool.PendingWorkItemCount} on {ThreadPool.ThreadCount} threads. "
                + $"Runner log: {RunnerLog()}"
        );
    }

    public async Task<ICustomDataSocketConnection> OpenAsync(Uri endpoint, CancellationToken ct)
    {
        if (Interlocked.Decrement(ref _unanswered) >= 0)
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);

        // The message of a real refusal can hold the full address, token and all.
        if (Interlocked.Decrement(ref _refusals) >= 0)
            throw new IOException($"Unable to connect to {endpoint}.");

        ConnectedEndpoints.Add(endpoint);
        Interlocked.Increment(ref _openConnections);
        Connection connection = new(this, _line.Reader);
        _connected.Release();
        return connection;
    }

    private void End(Exception? fault)
    {
        Channel<string?> ended = _line;
        _line = Channel.CreateUnbounded<string?>();
        ended.Writer.TryComplete(fault);
    }

    private sealed class Connection(ScriptedSocketSource source, ChannelReader<string?> messages)
        : ICustomDataSocketConnection
    {
        public async IAsyncEnumerable<string?> ReceiveAsync(
            [EnumeratorCancellation] CancellationToken ct
        )
        {
            await foreach (string? message in messages.ReadAllAsync(ct))
            {
                yield return message;
                source._handled.Release();
            }
        }

        public Task SendAsync(string message, CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            Interlocked.Decrement(ref source._openConnections);
            return ValueTask.CompletedTask;
        }
    }
}
