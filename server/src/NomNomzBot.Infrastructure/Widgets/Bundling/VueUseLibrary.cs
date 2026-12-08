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

namespace NomNomzBot.Infrastructure.Widgets.Bundling;

/// <summary>
/// VueUse for Vue widgets: <c>import { useNow } from '@vueuse/core'</c>. The bot carries the files, so a build needs
/// no npm, and only the functions a widget uses end up in it.
/// </summary>
internal static class VueUseLibrary
{
    public const string ModuleName = "@vueuse/core";

    private const string CoreFolder = "node_modules/@vueuse/core/";
    private const string SharedFolder = CoreFolder + "node_modules/@vueuse/shared/";

    // "sideEffects": false lets esbuild leave out every function that is not used.
    private const string Package = """{"main":"index.js","type":"module","sideEffects":false}""";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Files = new(() =>
        new Dictionary<string, string>
        {
            [CoreFolder + "package.json"] = Package,
            [CoreFolder + "index.js"] = Read("vueuse-core.js"),
            [SharedFolder + "package.json"] = Package,
            [SharedFolder + "index.js"] = Read("vueuse-shared.js"),
        }
    );

    /// <summary>Puts VueUse next to the project's files when one of them names it.</summary>
    public static void AddWhenUsed(Dictionary<string, string> files)
    {
        if (!files.Values.Any(text => text.Contains(ModuleName, StringComparison.Ordinal)))
            return;

        foreach ((string path, string text) in Files.Value)
            files[path] = text;
    }

    private static string Read(string fileName)
    {
        using System.IO.Stream stream = Assembly
            .GetExecutingAssembly()
            .GetManifestResourceStream($"NomNomzBot.Infrastructure.Widgets.Vendor.{fileName}")!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
