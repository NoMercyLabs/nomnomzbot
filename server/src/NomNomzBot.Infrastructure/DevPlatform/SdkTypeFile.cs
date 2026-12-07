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

using System.Text;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>Reads a written part of the SDK types (<c>DevPlatform/Sdk/*.d.ts</c>), without its license header.</summary>
internal static class SdkTypeFile
{
    public static string Read(string name)
    {
        string resource = $"NomNomzBot.Infrastructure.DevPlatform.Sdk.{name}.d.ts";
        using System.IO.Stream stream =
            typeof(SdkTypeFile).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{resource}' was not found."
            );
        using StreamReader reader = new(stream, Encoding.UTF8);
        IEnumerable<string> lines = reader
            .ReadToEnd()
            .ReplaceLineEndings("\n")
            .Split('\n')
            .SkipWhile(line => line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal));
        return string.Join(Environment.NewLine, lines).TrimEnd();
    }
}
