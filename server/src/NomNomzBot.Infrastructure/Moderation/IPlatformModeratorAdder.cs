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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Makes a viewer a moderator on one platform. A platform without an API for it registers none.
/// <c>userId</c> is the platform's own user id.
/// </summary>
public interface IPlatformModeratorAdder
{
    string Provider { get; }

    Task<Result> AddAsync(Guid broadcasterId, string userId, CancellationToken ct);
}
