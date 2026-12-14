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
/// Turns one validated edit into the one OBS request it is. No edit maps to a Program or Preview scene switch.
/// <c>AddWidget</c> is not one request: the overlay install service places it.
/// </summary>
public static class ObsLayoutEditRequests
{
    public static ObsRequest For(ObsLayoutEdit edit) =>
        edit.Type switch
        {
            ObsLayoutEditType.SetTransform => ObsWriteRequests.SceneItemTransform(
                edit.SceneName!,
                edit.SceneItemId!.Value,
                TransformFields(edit.Transform!)
            ),
            ObsLayoutEditType.SetEnabled => ObsWriteRequests.SceneItemEnabled(
                edit.SceneName!,
                edit.SceneItemId!.Value,
                edit.Enabled!.Value
            ),
            ObsLayoutEditType.SetLocked => ObsWriteRequests.SceneItemLocked(
                edit.SceneName!,
                edit.SceneItemId!.Value,
                edit.Locked!.Value
            ),
            ObsLayoutEditType.SetIndex => ObsWriteRequests.SceneItemIndex(
                edit.SceneName!,
                edit.SceneItemId!.Value,
                edit.Index!.Value
            ),
            ObsLayoutEditType.RemoveItem => ObsWriteRequests.RemoveSceneItem(
                edit.SceneName!,
                edit.SceneItemId!.Value
            ),
            ObsLayoutEditType.SetFilterEnabled => ObsWriteRequests.SourceFilterEnabled(
                edit.SourceName!,
                edit.FilterName!,
                edit.Enabled!.Value
            ),
            ObsLayoutEditType.SetInputSettings => ObsWriteRequests.InputSettings(
                edit.InputName!,
                ObsInputSettingsPolicy.ToObsValues(edit.InputSettings!)
            ),
            _ => throw new ArgumentOutOfRangeException(
                nameof(edit),
                edit.Type,
                "This edit is not one OBS request."
            ),
        };

    /// <summary>Only the transform fields that are set, in obs-websocket v5 field names.</summary>
    public static Dictionary<string, object?> TransformFields(ObsTransformEdit transform)
    {
        (string Key, object? Value)[] fields =
        [
            ("positionX", transform.PositionX),
            ("positionY", transform.PositionY),
            ("scaleX", transform.ScaleX),
            ("scaleY", transform.ScaleY),
            ("rotation", transform.Rotation),
            ("alignment", transform.Alignment),
            ("boundsType", transform.BoundsType),
            ("boundsAlignment", transform.BoundsAlignment),
            ("boundsWidth", transform.BoundsWidth),
            ("boundsHeight", transform.BoundsHeight),
            ("cropLeft", transform.CropLeft),
            ("cropTop", transform.CropTop),
            ("cropRight", transform.CropRight),
            ("cropBottom", transform.CropBottom),
        ];
        return fields
            .Where(field => field.Value is not null)
            .ToDictionary(field => field.Key, field => field.Value);
    }
}
