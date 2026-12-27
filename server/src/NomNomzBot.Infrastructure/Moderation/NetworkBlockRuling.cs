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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// One operator decision. A person who erased their data and came back on two accounts is two users, and each holds
/// a copy of the block. The copies are banned, listed and lifted as one.
/// </summary>
internal sealed record NetworkBlockRuling(
    DateTime AppliedAt,
    Guid AppliedByPrincipalId,
    string TargetTwitchUserId
)
{
    public static NetworkBlockRuling Of(NetworkBlock block) =>
        new(block.AppliedAt, block.AppliedByPrincipalId, block.TargetTwitchUserId);

    /// <summary>Every copy of the ruling, tracked, in a fixed order.</summary>
    public Task<List<NetworkBlock>> CopiesAsync(
        IApplicationDbContext db,
        CancellationToken cancellationToken
    ) =>
        db
            .NetworkBlocks.Where(block =>
                block.AppliedAt == AppliedAt
                && block.AppliedByPrincipalId == AppliedByPrincipalId
                && block.TargetTwitchUserId == TargetTwitchUserId
            )
            .OrderBy(block => block.Id)
            .ToListAsync(cancellationToken);
}
