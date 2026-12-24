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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Chat;

public sealed class ChatParticipantsService(
    IApplicationDbContext db,
    ITwitchChatAssetsApi chatAssets,
    ChatParticipantsCache cache
) : IChatParticipantsService
{
    public Task<Result<ChatParticipantsDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        _ = (db, chatAssets, cache);
        return Task.FromResult(Result.Success(new ChatParticipantsDto([], 0, null, [])));
    }
}
