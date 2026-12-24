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
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Keeps one channel's chat list for a short time, so many open dashboards cost one read. A failure or a
/// problem is not kept: the next ask reads again.
/// </summary>
public sealed class ChatParticipantsCache(TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private sealed class Slot
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public ChatParticipantsDto? Held { get; set; }
        public DateTimeOffset Until { get; set; }
    }

    private readonly ConcurrentDictionary<Guid, Slot> _slots = new();

    public async Task<Result<ChatParticipantsDto>> GetAsync(
        Guid broadcasterId,
        Func<Task<Result<ChatParticipantsDto>>> read,
        CancellationToken ct
    )
    {
        Slot slot = _slots.GetOrAdd(broadcasterId, _ => new());
        await slot.Gate.WaitAsync(ct);
        try
        {
            if (slot.Held is not null && timeProvider.GetUtcNow() < slot.Until)
                return Result.Success(slot.Held);

            Result<ChatParticipantsDto> result = await read();
            if (result is { IsSuccess: true, Value.Problem: null })
            {
                slot.Held = result.Value;
                slot.Until = timeProvider.GetUtcNow() + Lifetime;
            }

            return result;
        }
        finally
        {
            slot.Gate.Release();
        }
    }
}
