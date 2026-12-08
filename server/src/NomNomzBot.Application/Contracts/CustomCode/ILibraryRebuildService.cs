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

namespace NomNomzBot.Application.Contracts.CustomCode;

/// <summary>
/// One script or widget that was built again because a library it uses changed. <c>Error</c> is null when the new
/// build is live, and the reason when it failed; after a failure the old build stays live.
/// </summary>
public sealed record LibraryRebuildDto(Guid Id, string Name, string Kind, string? Error)
{
    public const string WidgetKind = "widget";
}

/// <summary>Builds every script and widget that uses a library again, so they all run its published code.</summary>
public interface ILibraryRebuildService
{
    /// <summary>Returns what was built, by name. Empty when the script is not a library or nothing uses it.</summary>
    Task<IReadOnlyList<LibraryRebuildDto>> RebuildUsersAsync(
        Guid codeScriptId,
        CancellationToken cancellationToken = default
    );
}
