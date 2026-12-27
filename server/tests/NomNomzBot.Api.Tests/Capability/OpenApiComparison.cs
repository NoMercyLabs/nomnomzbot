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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using NomNomzBot.Api.Tests.Hosting;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// The REST endpoint list against <c>server/openapi/v1.json</c>. Both sides are keyed on
/// "VERB normalized-path"; the result names every entry that only one side has.
/// </summary>
public static partial class OpenApiComparison
{
    private static readonly string[] Verbs =
    [
        "get",
        "post",
        "put",
        "delete",
        "patch",
        "head",
        "options",
    ];

    public sealed record Result(
        int RestCount,
        int OpenApiCount,
        IReadOnlyList<string> OnlyInRest,
        IReadOnlyList<string> OnlyInOpenApi
    );

    public static Result Compare()
    {
        HashSet<string> rest = [];
        foreach (RouteEndpoint endpoint in ApiEndpointSurface.All)
        {
            string path = Normalize(endpoint.RoutePattern.RawText ?? string.Empty);
            string[] verbs =
            [
                .. endpoint
                    .Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()
                    ?.HttpMethods
                    ?? [],
            ];
            foreach (string verb in verbs.Where(v => v != "HEAD"))
                rest.Add($"{verb.ToUpperInvariant()} {path}");
        }

        HashSet<string> openApi = ReadOpenApi();
        return new(
            rest.Count,
            openApi.Count,
            [.. rest.Except(openApi).Order(StringComparer.Ordinal)],
            [.. openApi.Except(rest).Order(StringComparer.Ordinal)]
        );
    }

    private static HashSet<string> ReadOpenApi()
    {
        string file = Path.Combine(CapabilityDump.ServerRoot(), "openapi", "v1.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
        HashSet<string> keys = [];
        foreach (JsonProperty path in document.RootElement.GetProperty("paths").EnumerateObject())
        foreach (JsonProperty operation in path.Value.EnumerateObject())
        {
            if (Verbs.Contains(operation.Name))
                keys.Add($"{operation.Name.ToUpperInvariant()} {Normalize(path.Name)}");
        }

        return keys;
    }

    /// <summary>One route template with every parameter as <c>{}</c>, in lower case, with a leading slash.</summary>
    public static string Normalize(string route)
    {
        string noConstraint = ConstraintPattern().Replace(route, "{$1}");
        string anonymous = ParameterPattern().Replace(noConstraint, "{}");
        return "/" + anonymous.Trim('/').ToLowerInvariant();
    }

    [GeneratedRegex(
        @"\{(\*?[A-Za-z0-9_]+)[:=?][^}]*\}",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ConstraintPattern();

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ParameterPattern();
}
