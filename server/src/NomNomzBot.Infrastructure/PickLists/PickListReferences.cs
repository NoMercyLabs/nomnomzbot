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

using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Counters;
using NomNomzBot.Infrastructure.Platform.Templating.Parsing;

namespace NomNomzBot.Infrastructure.PickLists;

/// <summary>
/// Reads a template text the way the renderer does and tells whether it draws from one pick list: as
/// <c>{list.pick.name}</c> or as any <c>{list.*:name}</c> form, also nested in another token.
/// </summary>
internal static class PickListReferences
{
    private const string PickPrefix = "list.pick.";

    public static TextReference Read(string text, string listName)
    {
        bool uses = false;
        bool unknown = false;

        foreach (PlaceholderNode node in Tokens(TemplateParser.Parse(text)))
        {
            string key = PlaceholderNode.TextOf(node.Key).Trim();
            IReadOnlyList<TemplateNode>? named = NameNodes(node, key);
            if (named is null)
                continue;

            // A token inside the name picks the list at run time, so it may be this one.
            if (named.Any(part => part is PlaceholderNode))
                unknown = true;
            else if (IsName(NameOf(key, named), listName))
                uses = true;
        }

        return new TextReference(uses, unknown);
    }

    /// <summary>The nodes that name the list; null when the token reads no named list.</summary>
    private static IReadOnlyList<TemplateNode>? NameNodes(PlaceholderNode node, string key)
    {
        if (key.StartsWith(PickPrefix, StringComparison.OrdinalIgnoreCase))
            return node.Key;

        return ListTemplateHelpers.NamedListKeys.Contains(key) ? node.Arguments?[0] : null;
    }

    private static string NameOf(string key, IReadOnlyList<TemplateNode> named)
    {
        if (key.StartsWith(PickPrefix, StringComparison.OrdinalIgnoreCase))
            return key[PickPrefix.Length..];

        return PlaceholderNode.TextOf(named);
    }

    private static bool IsName(string written, string listName) =>
        string.Equals(written.Trim(), listName, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<PlaceholderNode> Tokens(IReadOnlyList<TemplateNode> nodes) =>
        nodes
            .OfType<PlaceholderNode>()
            .SelectMany(node =>
                Tokens(node.Key).Concat((node.Arguments ?? []).SelectMany(Tokens)).Prepend(node)
            );
}
