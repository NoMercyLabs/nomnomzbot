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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Widgets.Services;

/// <summary>
/// Turns one TypeScript source into plain JavaScript without bundling it. The settings reader needs only this, so a
/// widget project and a code script project read their <c>NomNomz.defineSettings</c> call through the same stripper.
/// </summary>
public interface ITypeScriptStripper
{
    /// <summary>
    /// Strips the TypeScript types from one source (esbuild's ts loader, no bundling) and returns plain JavaScript that
    /// ends with esbuild's inline source map, so a position in the JavaScript maps back to the author's line. A source
    /// esbuild cannot read is a failure carrying its file, line and column.
    /// </summary>
    Task<Result<string>> StripTypesAsync(
        string typeScript,
        CancellationToken cancellationToken = default
    );
}
