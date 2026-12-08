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

using System.Reflection;
using System.Xml.Linq;

namespace NomNomzBot.Infrastructure.Localization;

/// <summary>The embedded English texts the dashboard shares, by translation key (<c>a.b</c> is stored as <c>a_b</c>).</summary>
internal static class EnglishStrings
{
    private const string ResourcePrefix = "NomNomzBot.Infrastructure.I18n.En.";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Strings = new(Load);

    public static bool Has(string key) => Find(key) is not null;

    public static string? Find(string key) =>
        Strings.Value.GetValueOrDefault(key.Replace('.', '_'));

    private static Dictionary<string, string> Load()
    {
        Assembly assembly = typeof(EnglishStrings).Assembly;
        Dictionary<string, string> strings = new(StringComparer.Ordinal);
        foreach (
            string name in assembly
                .GetManifestResourceNames()
                .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        )
        {
            using System.IO.Stream stream = assembly.GetManifestResourceStream(name)!;
            foreach (XElement element in XDocument.Load(stream).Root!.Elements("string"))
                strings[element.Attribute("name")!.Value] = element.Value;
        }
        return strings;
    }
}
