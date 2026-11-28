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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Templating;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Template helpers and variables: the static as-built rows of <see cref="TemplateHelperRegistry"/> plus the
/// rows of every <see cref="ITemplateHelperProvider"/>. The second method is the aggregate the app serves,
/// <see cref="ITemplateHelperRegistry"/>. The model holds no argument list; only <c>LazyArguments</c> is known.
/// </summary>
public static class HelperSurfaceExtractor
{
    public static RawList Extract()
    {
        List<(string Origin, TemplateHelperEntry Entry)> rows =
        [
            .. TemplateHelperRegistry.All.Select(e => ("static registry", e)),
        ];
        foreach (
            Type type in CapabilityContainer.RegisteredImplementationsOf(
                typeof(ITemplateHelperProvider)
            )
        )
        {
            ITemplateHelperProvider provider = CapabilityContainer.Create<ITemplateHelperProvider>(
                type
            );
            rows.AddRange(provider.Entries.Select(e => ($"provider {type.Name}", e)));
        }

        List<object> entries =
        [
            .. rows.DistinctBy(r => r.Entry.Key, StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r.Entry.Key, StringComparer.Ordinal)
                .Select<(string Origin, TemplateHelperEntry Entry), object>(r => new
                {
                    Name = r.Entry.Key,
                    Kind = "get",
                    Source = r.Origin,
                    Contexts = r.Entry.Contexts.Select(c => c.ToString()).ToList(),
                    Description = r.Entry.Description.Key,
                    r.Entry.Prefix,
                    r.Entry.EventScoped,
                    r.Entry.Sample,
                    r.Entry.LazyArguments,
                    Arguments = "not modeled: only LazyArguments is known",
                    Freshness = r.Entry.Freshness.ToString(),
                    Scope = r.Entry.Scope.ToString(),
                }),
        ];

        int served = CapabilityContainer
            .Provider.GetRequiredService<ITemplateHelperRegistry>()
            .All.Count;
        string explanation =
            $"rows before de-duplication by key: {rows.Count}; entries kept: {entries.Count}; app aggregate: {served}.";
        return new(
            "helpers.json",
            "helpers",
            entries,
            "resolved ITemplateHelperRegistry.All (the aggregate the app serves)",
            served,
            explanation
        );
    }
}
