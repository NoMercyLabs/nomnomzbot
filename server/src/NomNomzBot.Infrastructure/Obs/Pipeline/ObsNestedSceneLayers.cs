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

namespace NomNomzBot.Infrastructure.Obs.Pipeline;

/// <summary>
/// One scene placed as a layer. <see cref="Container"/> is the scene, or the group inside the scene, that holds the
/// scene item: it is the <c>sceneName</c> OBS wants when the item is written by <see cref="SceneItemId"/>.
/// </summary>
public sealed record ObsNestedSceneLayer(
    string Host,
    string Container,
    int SceneItemId,
    string Nested
);

/// <summary>
/// The one rule for "which items of a host scene are nested scenes": an item that is neither a group nor an input,
/// found directly in the host scene or one level deep inside one of its groups. The picker and the action both read
/// the layers through it, so they never disagree.
/// </summary>
internal static class ObsNestedSceneLayers
{
    public static IEnumerable<ObsNestedSceneLayer> In(ObsLayoutSceneDto host)
    {
        IEnumerable<(string Container, ObsLayoutItemDto Item)> direct = host.Items.Select(item =>
            (host.Name, item)
        );
        IEnumerable<(string Container, ObsLayoutItemDto Item)> grouped = host
            .Items.Where(item => item.IsGroup)
            .SelectMany(group => (group.Children ?? []).Select(child => (group.SourceName, child)));

        return direct
            .Concat(grouped)
            .Where(entry => !entry.Item.IsGroup && entry.Item.InputKind is null)
            .Select(entry => new ObsNestedSceneLayer(
                host.Name,
                entry.Container,
                entry.Item.SceneItemId,
                entry.Item.SourceName
            ));
    }
}
