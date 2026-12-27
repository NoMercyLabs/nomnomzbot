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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>One ban as its <c>ban:</c> row stores it. An old row can lack any of it, also the date.</summary>
public sealed record BanEntry(
    string UserId,
    string? Username,
    string? DisplayName,
    string? ProfileImageUrl,
    string? Reason,
    string? BannedBy,
    DateTime? BannedAt
);
