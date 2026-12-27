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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The person who started a run and their role in the channel, for a run that did not start in chat (chat reads
/// the badges on the message itself). The one source of <c>user.role</c> for rewards, events and live test runs.
/// </summary>
internal static class TriggerRole
{
    /// <summary>Our user id, or the person behind a platform's user id; null for nobody or an unknown person.</summary>
    public static async Task<Guid?> PersonIdAsync(
        IApplicationDbContext db,
        string? platform,
        string triggeredBy,
        CancellationToken ct
    )
    {
        if (Guid.TryParse(triggeredBy, out Guid userId))
            return userId;

        if (string.IsNullOrEmpty(triggeredBy) || string.IsNullOrEmpty(platform))
            return null;

        return await db.UsersOnPlatform(platform, triggeredBy)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The role token of that person in the channel; null when it is not known, never a guess.</summary>
    public static async Task<string?> TokenOfAsync(
        IApplicationDbContext db,
        IRoleResolver roles,
        Guid broadcasterId,
        string platform,
        string triggeredBy,
        CancellationToken ct
    )
    {
        Guid? personId = await PersonIdAsync(db, platform, triggeredBy, ct);
        if (personId is null)
            return null;

        Result<int> level = await roles.ResolveEffectiveLevelAsync(
            personId.Value,
            broadcasterId,
            ct
        );
        return level.IsSuccess switch
        {
            true => ChatRole.ToToken(AuthorizationLadder.FromLevelValue(level.Value)),
            false => null,
        };
    }
}
