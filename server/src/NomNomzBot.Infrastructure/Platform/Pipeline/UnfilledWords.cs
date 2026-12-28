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

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// Words nobody typed after a command stay in the text as written, such as <c>{args.1}</c>. A step that saves or
/// shows the text must refuse them.
/// </summary>
internal static partial class UnfilledWords
{
    public static bool In(string text) => Placeholder().IsMatch(text);

    [GeneratedRegex(@"\{args[^{}]*\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();
}
