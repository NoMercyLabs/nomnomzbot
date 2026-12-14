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
/// Lookups over one scene layout read. A container is a scene or a group: something that holds items. A source
/// shared by several containers (one webcam placed in many scenes, a scene nested in another) has every one of
/// them as a holder.
/// </summary>
public sealed class ObsLayoutMap
{
    private readonly HashSet<string> _scenes;
    private readonly Dictionary<string, IReadOnlyList<ObsLayoutItemDto>> _containers = new(
        StringComparer.Ordinal
    );
    private readonly Dictionary<string, List<string>> _holders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<ObsFilterDto>> _filters = new(
        StringComparer.Ordinal
    );
    private readonly Dictionary<string, string> _inputKinds = new(StringComparer.Ordinal);

    public ObsLayoutMap(ObsSceneLayoutDto layout)
    {
        _scenes = new HashSet<string>(layout.Scenes.Select(s => s.Name), StringComparer.Ordinal);
        foreach (ObsLayoutSceneDto scene in layout.Scenes)
        {
            _containers[scene.Name] = scene.Items;
            _filters[scene.Name] = scene.Filters ?? [];
            foreach (ObsLayoutItemDto group in scene.Items.Where(item => item.IsGroup))
                _containers.TryAdd(group.SourceName, group.Children ?? []);
        }

        foreach ((string container, IReadOnlyList<ObsLayoutItemDto> items) in _containers)
        foreach (ObsLayoutItemDto item in items)
            Index(container, item);
    }

    public bool IsScene(string name) => _scenes.Contains(name);

    public bool IsContainer(string name) => _containers.ContainsKey(name);

    /// <summary>The items of a scene or group, bottom to top; empty when there is no such container.</summary>
    public IReadOnlyList<ObsLayoutItemDto> ItemsOf(string container) =>
        _containers.GetValueOrDefault(container) ?? [];

    public ObsLayoutItemDto? FindItem(string container, int sceneItemId) =>
        ItemsOf(container).FirstOrDefault(item => item.SceneItemId == sceneItemId);

    /// <summary>Every scene or group that holds the source, in layout order.</summary>
    public IReadOnlyList<string> HoldersOf(string sourceName) =>
        _holders.GetValueOrDefault(sourceName) ?? [];

    public IReadOnlyList<ObsFilterDto> FiltersOf(string sourceName) =>
        _filters.GetValueOrDefault(sourceName) ?? [];

    /// <summary>The input kind as OBS reports it; null for a scene, a group, or a source no scene holds.</summary>
    public string? InputKindOf(string inputName) => _inputKinds.GetValueOrDefault(inputName);

    private void Index(string container, ObsLayoutItemDto item)
    {
        if (!_holders.TryGetValue(item.SourceName, out List<string>? holders))
        {
            holders = [];
            _holders[item.SourceName] = holders;
        }
        if (!holders.Contains(container))
            holders.Add(container);

        _filters.TryAdd(item.SourceName, item.Filters ?? []);
        if (item.InputKind is { } kind)
            _inputKinds.TryAdd(item.SourceName, kind);
    }
}
