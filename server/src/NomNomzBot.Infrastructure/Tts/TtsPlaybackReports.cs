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
using NomNomzBot.Application.Contracts.Tts;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Takes the reports of the overlay page and hands the answer of a clear to the refund that waits for it.
/// Singleton: the page answers on its own connection, not in the request that sent the clear.
/// </summary>
public sealed class TtsPlaybackReports(TtsPaidLineLedger ledger, TimeProvider clock)
    : ITtsPlaybackReports
{
    /// <summary>An open page answers in milliseconds; a page that is silent this long is treated as closed.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<
        (Guid BroadcasterId, Guid ClearId),
        TaskCompletionSource<IReadOnlyList<int>>
    > _openClears = new();

    public bool LineStarted(Guid broadcasterId, int lineId) =>
        ledger.MarkHeard(broadcasterId, lineId);

    public void QueueCleared(Guid broadcasterId, Guid clearId, IReadOnlyList<int> droppedLineIds)
    {
        if (
            _openClears.TryGetValue(
                (broadcasterId, clearId),
                out TaskCompletionSource<IReadOnlyList<int>>? answer
            )
        )
            answer.TrySetResult(droppedLineIds);
    }

    /// <summary>Opens a clear for an answer. Call it before the clear is sent; <see cref="AnswerAsync"/> closes it.</summary>
    public Guid OpenClear(Guid broadcasterId)
    {
        Guid clearId = Guid.CreateVersion7();
        _openClears[(broadcasterId, clearId)] = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        return clearId;
    }

    /// <summary>The lines the page dropped for this clear; empty when it does not answer in time.</summary>
    public async Task<IReadOnlyList<int>> AnswerAsync(TtsQueueClear clear, bool wait)
    {
        (Guid, Guid) key = (clear.BroadcasterId, clear.Id);
        if (!_openClears.TryGetValue(key, out TaskCompletionSource<IReadOnlyList<int>>? answer))
            return [];

        try
        {
            return wait switch
            {
                true => await answer.Task.WaitAsync(AnswerTimeout, clock),
                false => [],
            };
        }
        catch (TimeoutException)
        {
            return [];
        }
        finally
        {
            _openClears.TryRemove(key, out _);
        }
    }
}
