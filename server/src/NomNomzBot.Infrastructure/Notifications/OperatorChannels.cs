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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>Finds the channels whose owner runs this bot: only there a warning about the bot itself helps.</summary>
internal static class OperatorChannels
{
    public static Task<bool> IsOperatorChannelAsync(
        this IApplicationDbContext db,
        Guid channelId,
        CancellationToken cancellationToken
    ) =>
        db
            .Channels.IgnoreQueryFilters()
            .AnyAsync(
                channel => channel.Id == channelId && channel.User.IsPlatformPrincipal,
                cancellationToken
            );
}
