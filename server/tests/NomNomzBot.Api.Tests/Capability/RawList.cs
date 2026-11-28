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

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// One raw surface list: its entries, and the count a second, independent method gives. A difference between
/// the two counts has a written reason in <see cref="Explanation"/>; an empty reason means the counts agree.
/// </summary>
public sealed record RawList(
    string File,
    string Name,
    IReadOnlyList<object> Entries,
    string SecondMethod,
    int SecondCount,
    string Explanation
)
{
    public int Count => Entries.Count;

    public bool CountsAgree => Count == SecondCount;
}
