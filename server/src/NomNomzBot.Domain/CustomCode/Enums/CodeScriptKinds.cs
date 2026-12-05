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

namespace NomNomzBot.Domain.CustomCode.Enums;

/// <summary>
/// The kind of a <c>CodeScript</c>. A <see cref="Script"/> runs from a trigger. A <see cref="Library"/> has no
/// trigger and never runs; other scripts of the same channel import its code as <c>@lib/&lt;name&gt;</c>.
/// The values are the project manifest's <c>kind</c> strings.
/// </summary>
public static class CodeScriptKinds
{
    public const string Script = "script";
    public const string Library = "library";

    public static bool IsLibrary(string? kind) =>
        string.Equals(kind, Library, StringComparison.OrdinalIgnoreCase);

    /// <summary>The stored kind for a manifest kind: <see cref="Library"/> or, for anything else, <see cref="Script"/>.</summary>
    public static string FromManifestKind(string? manifestKind) =>
        IsLibrary(manifestKind) ? Library : Script;
}
