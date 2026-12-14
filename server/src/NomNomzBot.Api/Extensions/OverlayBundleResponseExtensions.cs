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

using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Api.Extensions;

/// <summary>
/// How a widget's compiled bundle goes on the wire. The anonymous overlay bundle route and the signed-in build
/// route both use it, so one widget kind never gets two content types.
/// </summary>
public static class OverlayBundleResponseExtensions
{
    /// <summary>The header that tells the overlay host which framework runtime a bundle needs.</summary>
    public const string FrameworkHeader = "X-Widget-Framework";

    /// <summary>A vanilla widget's bundle is browser-ready HTML; a framework widget's is a JS module.</summary>
    public static string ContentType(this OverlayBundle bundle) =>
        (bundle.Framework == "vanilla") switch
        {
            true => "text/html; charset=utf-8",
            false => "application/javascript; charset=utf-8",
        };
}
