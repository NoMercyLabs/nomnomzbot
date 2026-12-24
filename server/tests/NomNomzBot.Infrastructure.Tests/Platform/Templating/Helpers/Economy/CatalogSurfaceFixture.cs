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

using NomNomzBot.Application.Abstractions.Templating;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.Economy;

/// <summary>The variables a store purchase brings into the command or pipeline it starts, for the cross-surface matrix.</summary>
internal static class CatalogSurfaceFixture
{
    public static void Seed(TemplateHelperContext surface, Dictionary<string, string> seeds)
    {
        if (surface is not (TemplateHelperContext.Command or TemplateHelperContext.Pipeline))
            return;

        seeds["catalog.item.id"] = "0192b400-0000-7000-8000-00000000ca01";
        seeds["catalog.item.name"] = "Sound Alert";
        seeds["catalog.item.cost"] = "500";
        seeds["catalog.purchase.id"] = "42";
    }
}
