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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Platform.Templating.Parsing;
using NomNomzBot.Infrastructure.Platform.Templating.Rendering;
using NomNomzBot.Infrastructure.Platform.Text;

namespace NomNomzBot.Infrastructure.Platform.Templating;

/// <summary>
/// Save-time implementation of <see cref="ITemplateHelperValidator"/> (S042) — parses the template with the
/// SAME <see cref="TemplateParser"/> <see cref="TemplateResolver"/> uses, takes every innermost token, then
/// checks each against the injected <see cref="ITemplateHelperRegistry"/> for the given
/// context. A key valid in another context (e.g. <c>args.1</c> saved on an event response) or unknown
/// entirely (a typo) is rejected by name, with the nearest valid key suggested when one is close.
/// </summary>
public sealed class TemplateHelperValidator(ITemplateHelperRegistry registry)
    : ITemplateHelperValidator
{
    /// <summary>A validator that knows the as-built helpers only (no provider).</summary>
    public TemplateHelperValidator()
        : this(TemplateHelperRegistryAggregate.LegacyOnly) { }

    public Result Validate(string? template, TemplateHelperContext context) =>
        Validate(template, context, []);

    public Result Validate(
        string? template,
        TemplateHelperContext context,
        IReadOnlyCollection<string> extraKeys
    ) => Check(template, context, registry.ForContext(context), extraKeys, null);

    public Result ValidateForEvent(
        string? template,
        string eventType,
        IReadOnlyCollection<string> extraKeys
    )
    {
        bool known = EventResponsePresetCatalog.EventTypes.Contains(eventType);
        return Check(
            template,
            TemplateHelperContext.EventResponse,
            known switch
            {
                true => registry.ForContext(TemplateHelperContext.EventResponse, eventType),
                false => registry.ForContext(TemplateHelperContext.EventResponse),
            },
            extraKeys,
            known ? eventType : null
        );
    }

    private Result Check(
        string? template,
        TemplateHelperContext context,
        IReadOnlyList<TemplateHelperEntry> validForContext,
        IReadOnlyCollection<string> extraKeys,
        string? eventType
    )
    {
        if (string.IsNullOrEmpty(template))
            return Result.Success();

        // The innermost tokens: the ones the resolver knows before it renders (same as the resolver's fetch).
        List<string> unknownKeys = [];
        foreach (
            PlaceholderNode node in TemplateTree.StaticPlaceholders(TemplateParser.Parse(template))
        )
        {
            RenderedToken token = RenderedToken.FromStatic(node, _ => false);
            string key = token.Content.Trim();
            if (key.Length == 0)
                continue;

            // A provider's helper is valid by its key alone; its arguments are its own business.
            string helperKey = token.Key.Trim();
            bool providerHelper =
                registry.ProviderFor(helperKey) is not null
                && validForContext.Any(entry => entry.Matches(helperKey));

            bool valid =
                providerHelper
                || extraKeys.Contains(key, StringComparer.OrdinalIgnoreCase)
                || validForContext.Any(entry => entry.Matches(key));
            if (!valid && !unknownKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                unknownKeys.Add(key);
        }

        if (unknownKeys.Count == 0)
            return Result.Success();

        List<string> messages =
        [
            .. unknownKeys.Select(key =>
                DescribeOtherEvents(key, eventType)
                ?? DescribeUnknownKey(key, context, validForContext, extraKeys)
            ),
        ];
        return Errors.ValidationFailed(
            $"Unknown template helper(s): {string.Join("; ", messages)}."
        );
    }

    /// <summary>A helper this event does not fill but others do, with those events; null otherwise.</summary>
    private string? DescribeOtherEvents(string key, string? eventType)
    {
        if (eventType is null)
            return null;

        List<TemplateHelperEntry> matching =
        [
            .. registry.ForContext(TemplateHelperContext.EventResponse).Where(e => e.Matches(key)),
        ];
        List<string> events =
        [
            .. EventResponsePresetCatalog.EventTypes.Where(other =>
                TemplateHelperRegistry.ForEvent(matching, other).Count > 0
            ),
        ];
        return (events.Count == 0) switch
        {
            true => null,
            false => $"'{{{key}}}' is not filled by '{eventType}'; it is filled by "
                + string.Join(", ", events),
        };
    }

    private string DescribeUnknownKey(
        string key,
        TemplateHelperContext context,
        IReadOnlyList<TemplateHelperEntry> validForContext,
        IReadOnlyCollection<string> extraKeys
    )
    {
        List<TemplateHelperEntry> declaredElsewhere = [.. registry.All.Where(e => e.Matches(key))];
        if (declaredElsewhere.Count > 0)
            return TemplateSurfaceAvailability.DescribeMissing(key, context, declaredElsewhere);

        string? nearest = FindNearestKey(
            key,
            [.. extraKeys, .. validForContext.Where(e => e.Prefix is null).Select(e => e.Key)]
        );
        return (nearest is null) switch
        {
            true => $"'{{{key}}}' is not a recognized template helper",
            false =>
                $"'{{{key}}}' is not a recognized template helper (did you mean '{{{nearest}}}'?)",
        };
    }

    /// <summary>Cheapest-possible nearest-match: the registered literal key with the smallest Levenshtein
    /// distance, capped so an unrelated key is never suggested as a "did you mean".</summary>
    private static string? FindNearestKey(string key, IReadOnlyList<string> candidates)
    {
        const int maxDistance = 3;
        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (string candidate in candidates)
        {
            int distance = EditDistance.Between(key, candidate);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return bestDistance <= maxDistance ? best : null;
    }
}
