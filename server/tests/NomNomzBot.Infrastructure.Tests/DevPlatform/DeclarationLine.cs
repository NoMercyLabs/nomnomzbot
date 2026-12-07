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

using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.Tests.DevPlatform;

/// <summary>Reads one line of the emitted SDK declarations.</summary>
internal static partial class DeclarationLine
{
    [GeneratedRegex(@"'(?:\\.|[^'\\])*'")]
    private static partial Regex QuotedText();

    /// <summary>The line without its quoted texts: a helper description may hold the plain words "any" and "unknown".</summary>
    public static string WithoutTexts(string line) => QuotedText().Replace(line, "''");
}
