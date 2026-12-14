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
/// Checks one edit against the layout OBS reported: the fields its kind needs are there, and the scene, item,
/// filter or input it names exists. Whether a widget belongs to the channel is checked by the service.
/// </summary>
public static class ObsLayoutEditValidator
{
    private static readonly HashSet<string> BoundsTypes =
    [
        "OBS_BOUNDS_NONE",
        "OBS_BOUNDS_STRETCH",
        "OBS_BOUNDS_SCALE_INNER",
        "OBS_BOUNDS_SCALE_OUTER",
        "OBS_BOUNDS_SCALE_TO_WIDTH",
        "OBS_BOUNDS_SCALE_TO_HEIGHT",
        "OBS_BOUNDS_MAX_ONLY",
    ];

    /// <summary>Why the edit cannot run; null when it can.</summary>
    public static string? Check(ObsLayoutEdit edit, ObsLayoutMap map) =>
        edit.Type switch
        {
            ObsLayoutEditType.SetTransform => CheckItem(edit, map)
                ?? CheckTransform(edit.Transform),
            ObsLayoutEditType.SetEnabled => CheckItem(edit, map)
                ?? Required(edit.Enabled, "enabled"),
            ObsLayoutEditType.SetLocked => CheckItem(edit, map) ?? Required(edit.Locked, "locked"),
            ObsLayoutEditType.SetIndex => CheckItem(edit, map) ?? CheckIndex(edit, map),
            ObsLayoutEditType.RemoveItem => CheckItem(edit, map),
            ObsLayoutEditType.AddWidget => CheckWidgetTarget(edit, map),
            ObsLayoutEditType.SetFilterEnabled => CheckFilter(edit, map),
            ObsLayoutEditType.SetInputSettings => CheckInputSettings(edit, map),
            _ => "This kind of edit is not supported.",
        };

    private static string? Required(bool? value, string field) =>
        value is null ? $"Give \"{field}\"." : null;

    private static string? CheckItem(ObsLayoutEdit edit, ObsLayoutMap map)
    {
        if (string.IsNullOrWhiteSpace(edit.SceneName) || edit.SceneItemId is not { } itemId)
            return "Name the scene and the item id.";
        if (!map.IsContainer(edit.SceneName))
            return $"OBS has no scene or group named \"{edit.SceneName}\".";
        if (map.FindItem(edit.SceneName, itemId) is null)
            return $"OBS has no item {itemId} in \"{edit.SceneName}\".";
        return null;
    }

    private static string? CheckTransform(ObsTransformEdit? transform)
    {
        if (transform is null || ObsLayoutEditRequests.TransformFields(transform).Count == 0)
            return "Give at least one transform field.";
        if (transform.BoundsType is { } bounds && !BoundsTypes.Contains(bounds))
            return $"\"{bounds}\" is not an OBS bounds type.";

        double?[] crops =
        [
            transform.CropLeft,
            transform.CropTop,
            transform.CropRight,
            transform.CropBottom,
        ];
        return crops.Any(crop => crop < 0) ? "A crop cannot be negative." : null;
    }

    private static string? CheckIndex(ObsLayoutEdit edit, ObsLayoutMap map)
    {
        int count = map.ItemsOf(edit.SceneName!).Count;
        if (edit.Index is not { } index || index < 0 || index >= count)
            return $"The order must be between 0 and {count - 1}.";
        return null;
    }

    private static string? CheckWidgetTarget(ObsLayoutEdit edit, ObsLayoutMap map)
    {
        if (string.IsNullOrWhiteSpace(edit.SceneName) || !map.IsScene(edit.SceneName))
            return $"OBS has no scene named \"{edit.SceneName}\".";
        return edit.WidgetId is null ? "Name the widget to add." : null;
    }

    private static string? CheckFilter(ObsLayoutEdit edit, ObsLayoutMap map)
    {
        if (
            string.IsNullOrWhiteSpace(edit.SourceName) || string.IsNullOrWhiteSpace(edit.FilterName)
        )
            return "Name the source and the filter.";
        if (!map.FiltersOf(edit.SourceName).Any(filter => filter.Name == edit.FilterName))
            return $"\"{edit.SourceName}\" has no filter named \"{edit.FilterName}\".";
        return Required(edit.Enabled, "enabled");
    }

    private static string? CheckInputSettings(ObsLayoutEdit edit, ObsLayoutMap map)
    {
        if (string.IsNullOrWhiteSpace(edit.InputName) || edit.InputSettings is null)
            return "Name the input and give its settings.";
        if (map.InputKindOf(edit.InputName) is not { } kind)
            return $"OBS has no input named \"{edit.InputName}\" in any scene.";
        return ObsInputSettingsPolicy.Check(kind, edit.InputSettings);
    }
}
