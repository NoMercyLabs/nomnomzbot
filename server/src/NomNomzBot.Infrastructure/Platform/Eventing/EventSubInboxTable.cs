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
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

internal static class EventSubInboxTable
{
    public static DbSet<EventSubInboxMessage> EventSubInbox(this IApplicationDbContext db) =>
        db switch
        {
            DbContext context => context.Set<EventSubInboxMessage>(),
            _ => throw new InvalidOperationException(
                "The EventSub inbox needs an EF Core DbContext behind IApplicationDbContext."
            ),
        };
}
