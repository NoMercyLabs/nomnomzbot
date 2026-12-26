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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>What an erasure does with the rows of a person in one table.</summary>
internal enum ErasureOutcome
{
    /// <summary>The rows go.</summary>
    Deleted,

    /// <summary>The rows stay for others, without the person's names, words and platform ids.</summary>
    Nameless,

    /// <summary>The rows stay with the platform id, without names and words; the entry says why.</summary>
    Kept,
}
