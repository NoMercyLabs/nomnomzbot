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
using NomNomzBot.Application.Contracts.Pipeline;

namespace NomNomzBot.Api.Models;

/// <summary>Reads the query string of a choices request, for the dashboard and for an automation key.</summary>
public static class PipelineOptionRequest
{
    public static PipelineOptionQuery Read(
        HttpRequest request,
        PageRequestDto page,
        string? value,
        List<string>? context
    ) =>
        new(
            page.Search,
            value,
            new PaginationParams(page.Page, page.Take, page.Sort, page.Order),
            ParseContext(context),
            ReaderLanguage(request)
        );

    /// <summary>The primary subtag of the reader's first choice in <c>Accept-Language</c>: <c>nl-NL</c> is <c>nl</c>.</summary>
    private static string? ReaderLanguage(HttpRequest request) =>
        request
            .GetTypedHeaders()
            .AcceptLanguage.OrderByDescending(choice => choice.Quality ?? 1)
            .Select(choice => choice.Value.ToString().Split('-')[0].ToLowerInvariant())
            .FirstOrDefault();

    /// <summary>Reads the <c>context=name=value</c> query entries into a map; an entry without a name is dropped.</summary>
    private static Dictionary<string, string> ParseContext(List<string>? entries)
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in entries ?? [])
        {
            int split = entry.IndexOf('=');
            if (split > 0)
                map[entry[..split]] = entry[(split + 1)..];
        }

        return map;
    }
}
