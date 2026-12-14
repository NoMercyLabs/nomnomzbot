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

using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Infrastructure.Obs.LayoutEditor;

/// <summary>
/// Which scenes one edit changes. An edit changes the scene or group it is made in, and with it every scene that
/// nests that scene or group, followed upward. A filter or a setting sits on the source itself, so it changes every
/// scene that holds the source. Groups are followed but not listed: they are not scenes.
/// </summary>
public static class ObsLayoutReach
{
    /// <summary>How many nesting levels up the reach is followed.</summary>
    public const int MaxDepth = 16;

    /// <summary>The scenes the edit reaches, nearest first. Call only for an edit that passed validation.</summary>
    public static IReadOnlyList<string> Of(ObsLayoutEdit edit, ObsLayoutMap map) =>
        Upward(StartsOf(edit, map), map);

    private static IReadOnlyList<string> StartsOf(ObsLayoutEdit edit, ObsLayoutMap map) =>
        edit.Type switch
        {
            ObsLayoutEditType.SetFilterEnabled when map.IsContainer(edit.SourceName!) =>
            [
                edit.SourceName!,
            ],
            ObsLayoutEditType.SetFilterEnabled => map.HoldersOf(edit.SourceName!),
            ObsLayoutEditType.SetInputSettings => map.HoldersOf(edit.InputName!),
            _ => [edit.SceneName!],
        };

    // Breadth first, so nearer scenes come first; a scene seen once is never followed again, which also ends a
    // nesting cycle.
    private static List<string> Upward(IReadOnlyList<string> starts, ObsLayoutMap map)
    {
        List<string> reached = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        Queue<(string Name, int Depth)> next = new(starts.Select(name => (name, 0)));
        while (next.TryDequeue(out (string Name, int Depth) current))
        {
            if (!seen.Add(current.Name))
                continue;
            if (map.IsScene(current.Name))
                reached.Add(current.Name);
            if (current.Depth == MaxDepth)
                continue;
            foreach (string holder in map.HoldersOf(current.Name))
                next.Enqueue((holder, current.Depth + 1));
        }
        return reached;
    }
}
