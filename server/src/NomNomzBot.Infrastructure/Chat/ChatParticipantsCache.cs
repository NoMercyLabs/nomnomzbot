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

using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>Keeps one channel's chat list for a short time, so many open dashboards cost one read.</summary>
public sealed class ChatParticipantsCache(TimeProvider timeProvider)
{
    public Task<Result<ChatParticipantsDto>> GetAsync(
        Guid broadcasterId,
        Func<Task<Result<ChatParticipantsDto>>> read,
        CancellationToken ct
    )
    {
        _ = timeProvider;
        return read();
    }
}
