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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// One non-Twitch platform's moderator list, keyed by <see cref="Provider"/> the same way
/// <see cref="Domain.Chat.Interfaces.IChatPlatform"/> is. <see cref="ChannelPlatformModerator"/> picks the
/// roster for the channel's platform; a platform with no roster gets an honest NOT_SUPPORTED failure.
/// </summary>
public interface IPlatformModeratorRoster
{
    string Provider { get; }

    Task<Result<List<ModeratorDto>>> GetAsync(Guid broadcasterId, CancellationToken ct);

    Task<Result> AddAsync(Guid broadcasterId, string userId, CancellationToken ct);

    Task<Result> RemoveAsync(Guid broadcasterId, string userId, CancellationToken ct);
}
