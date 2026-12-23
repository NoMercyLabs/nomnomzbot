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
using FluentAssertions;

namespace NomNomzBot.Infrastructure.Tests;

/// <summary>Reads the dashboard's translation files from the repository, so a server catalogue can be held
/// against the words the dashboard shows for it.</summary>
internal static class DashboardWords
{
    public static JsonDocument Read(params string[] pathUnderDashboardSource)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "dashboard", "src")))
            dir = dir.Parent;

        dir.Should().NotBeNull("the test reads the dashboard words from the repository");
        return JsonDocument.Parse(
            File.ReadAllText(
                Path.Combine([dir.FullName, "dashboard", "src", .. pathUnderDashboardSource])
            )
        );
    }

    /// <summary>The words at a dotted message path, or null when there are none or they are blank.</summary>
    public static string? At(JsonElement root, string path)
    {
        JsonElement current = root;
        foreach (string part in path.Split('.'))
        {
            if (
                current.ValueKind != JsonValueKind.Object
                || !current.TryGetProperty(part, out current)
            )
                return null;
        }

        string? words = current.ValueKind == JsonValueKind.String ? current.GetString() : null;
        return string.IsNullOrWhiteSpace(words) ? null : words;
    }
}
