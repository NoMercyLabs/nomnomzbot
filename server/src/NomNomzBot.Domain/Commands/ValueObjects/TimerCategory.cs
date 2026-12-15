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

using System.ComponentModel.DataAnnotations;

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>
/// One category a timer is limited to, picked from a platform's own category search.
/// </summary>
/// <param name="Platform">The platform the category belongs to (twitch | kick | youtube).</param>
/// <param name="CategoryId">The platform's id for the category.</param>
/// <param name="Name">The category name as the platform shows it; this is what the live stream is compared with.</param>
public sealed record TimerCategory(
    [property: Required, MaxLength(20)] string Platform,
    [property: Required, MaxLength(100)] string CategoryId,
    [property: Required, MaxLength(255)] string Name
)
{
    /// <summary>Whether a stream on <paramref name="platform"/> in <paramref name="liveCategory"/> is in this category.</summary>
    public bool Covers(string platform, string? liveCategory) =>
        string.Equals(Platform, platform, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Name, liveCategory?.Trim(), StringComparison.OrdinalIgnoreCase);
}
