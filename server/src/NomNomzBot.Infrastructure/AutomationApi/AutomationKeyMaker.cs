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
using NomNomzBot.Application.AutomationApi.Dtos;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>The person who made an automation key: the key can do no more than this person may do now.</summary>
internal static class AutomationKeyMaker
{
    public static Task<Guid?> FindAsync(
        IApplicationDbContext db,
        AutomationPrincipal principal,
        CancellationToken ct
    ) =>
        db
            .AutomationApiTokens.Where(token =>
                token.BroadcasterId == principal.BroadcasterId && token.Id == principal.TokenId
            )
            .Select(token => (Guid?)token.CreatedByUserId)
            .FirstOrDefaultAsync(ct);
}
