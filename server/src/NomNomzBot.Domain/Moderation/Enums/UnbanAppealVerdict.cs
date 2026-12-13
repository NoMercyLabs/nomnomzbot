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

namespace NomNomzBot.Domain.Moderation.Enums;

/// <summary>What the spam check said about an unban appeal. A verdict only marks; it never acts.</summary>
public enum UnbanAppealVerdict
{
    /// <summary>No spam found, or the check did not run. The appeal is unmarked.</summary>
    None = 0,

    /// <summary>The appeal text looks like spam. A moderator still decides.</summary>
    Spam = 1,
}
