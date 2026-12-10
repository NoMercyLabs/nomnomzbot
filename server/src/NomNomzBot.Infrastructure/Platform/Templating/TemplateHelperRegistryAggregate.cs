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

namespace NomNomzBot.Infrastructure.Platform.Templating;

/// <summary>
/// The one <see cref="ITemplateHelperRegistry"/>: the static as-built rows of <see cref="TemplateHelperRegistry"/>
/// plus every scanned <see cref="ITemplateHelperProvider"/>'s rows, with one map from every canonical key
/// to its entry. Two claims on one key or namespace fail at start-up, never at render time.
/// </summary>
public sealed class TemplateHelperRegistryAggregate : ITemplateHelperRegistry
{
    /// <summary>The registry with no provider: what the engine knew before providers (tests, hand-built resolvers).</summary>
    public static TemplateHelperRegistryAggregate LegacyOnly { get; } = new([]);

    private readonly Dictionary<string, TemplateHelperEntry> _byKey = new(
        StringComparer.OrdinalIgnoreCase
    );

    private readonly Dictionary<string, ITemplateHelperProvider> _byNamespace = new(
        StringComparer.OrdinalIgnoreCase
    );

    private readonly Dictionary<TemplateHelperEntry, ITemplateHelperProvider> _providerOfEntry =
        new(ReferenceEqualityComparer.Instance);

    public TemplateHelperRegistryAggregate(IEnumerable<ITemplateHelperProvider> providers)
    {
        List<TemplateHelperEntry> all = [.. TemplateHelperRegistry.All];
        foreach (
            TemplateHelperEntry entry in TemplateHelperRegistry.All.Where(e => e.Prefix is null)
        )
            _byKey.TryAdd(entry.Key, entry);

        foreach (ITemplateHelperProvider provider in providers)
        {
            if (!_byNamespace.TryAdd(provider.Namespace, provider))
                throw new InvalidOperationException(
                    $"Two template helper providers claim the namespace '{provider.Namespace}'."
                );

            foreach (TemplateHelperEntry entry in provider.Entries)
            {
                if (!_byKey.TryAdd(entry.Key, entry))
                    throw new InvalidOperationException(
                        $"The template helper key '{entry.Key}' of provider '{provider.Namespace}' is already registered."
                    );
                all.Add(entry);
                _providerOfEntry[entry] = provider;
            }
        }

        All = all;
    }

    public IReadOnlyList<TemplateHelperEntry> All { get; }

    public IReadOnlyList<TemplateHelperEntry> ForContext(TemplateHelperContext context) =>
        [.. All.Where(e => e.Contexts.Contains(context))];

    public IReadOnlyList<TemplateHelperEntry> ForContext(
        TemplateHelperContext context,
        string eventType
    ) => TemplateHelperRegistry.ForEvent(ForContext(context), eventType);

    public TemplateHelperEntry? Find(string key) =>
        _byKey.TryGetValue(key, out TemplateHelperEntry? entry) switch
        {
            true => entry,
            false => All.FirstOrDefault(e => e.Matches(key)),
        };

    public ITemplateHelperProvider? ProviderFor(string key)
    {
        if (_providerOfEntry.Count == 0)
            return null;

        // An exact key is decided by the row that holds it; a prefix family only by a provider row.
        if (_byKey.TryGetValue(key, out TemplateHelperEntry? exact))
            return _providerOfEntry.GetValueOrDefault(exact);

        TemplateHelperEntry? family = _providerOfEntry.Keys.FirstOrDefault(e => e.Matches(key));
        return family is null ? null : _providerOfEntry[family];
    }
}
