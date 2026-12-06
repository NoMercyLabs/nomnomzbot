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

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The one fixed set of made-up viewers a test-event variant may use. A sample is always a test, and none of
/// these names is a real account.
/// </summary>
internal static class TestViewerNames
{
    public static readonly IReadOnlyList<(string DisplayName, string Login)> All =
    [
        ("Moss_Fern", "moss_fern"),
        ("PixelPete", "pixelpete"),
        ("Lantern_Lila", "lantern_lila"),
        ("OtterOnTheRocks", "otterontherocks"),
        ("Brisk_Birch", "brisk_birch"),
        ("QuietComet", "quietcomet"),
        ("Tidy_Tomato", "tidy_tomato"),
        ("NightOwlNora", "nightowlnora"),
    ];

    /// <summary>The same viewer for the same key on every call, so a variant payload is stable.</summary>
    public static (string DisplayName, string Login) For(string key)
    {
        int hash = 17;
        foreach (char c in key)
            hash = unchecked(hash * 31 + c) & 0x7fffffff;
        return All[hash % All.Count];
    }
}
