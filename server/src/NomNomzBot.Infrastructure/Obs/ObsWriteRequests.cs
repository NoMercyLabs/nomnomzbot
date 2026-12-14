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

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// The obs-websocket v5 requests the visual editor uses, built in one place, so the typed control calls and the
/// editor's edit batches send the same payloads.
/// </summary>
public static class ObsWriteRequests
{
    public static ObsRequest InputKindList() =>
        new("GetInputKindList", new Dictionary<string, object?> { ["unversioned"] = false });

    public static ObsRequest InputDefaultSettings(string inputKind) =>
        new(
            "GetInputDefaultSettings",
            new Dictionary<string, object?> { ["inputKind"] = inputKind }
        );

    /// <summary>Size and quality are sent only when set; OBS applies its own default otherwise.</summary>
    public static ObsRequest SourceScreenshot(ObsScreenshotRequest screenshot)
    {
        Dictionary<string, object?> data = new()
        {
            ["sourceName"] = screenshot.SourceName,
            ["imageFormat"] = screenshot.ImageFormat,
        };
        if (screenshot.Width is { } width)
            data["imageWidth"] = width;
        if (screenshot.Height is { } height)
            data["imageHeight"] = height;
        if (screenshot.CompressionQuality is { } quality)
            data["imageCompressionQuality"] = quality;
        return new("GetSourceScreenshot", data);
    }

    public static ObsRequest SceneItemTransform(
        string sceneName,
        int sceneItemId,
        IReadOnlyDictionary<string, object?> transform
    ) =>
        SceneItem(
            "SetSceneItemTransform",
            sceneName,
            sceneItemId,
            ("sceneItemTransform", transform)
        );

    public static ObsRequest SceneItemEnabled(string sceneName, int sceneItemId, bool enabled) =>
        SceneItem("SetSceneItemEnabled", sceneName, sceneItemId, ("sceneItemEnabled", enabled));

    public static ObsRequest SceneItemLocked(string sceneName, int sceneItemId, bool locked) =>
        SceneItem("SetSceneItemLocked", sceneName, sceneItemId, ("sceneItemLocked", locked));

    public static ObsRequest SceneItemIndex(string sceneName, int sceneItemId, int index) =>
        SceneItem("SetSceneItemIndex", sceneName, sceneItemId, ("sceneItemIndex", index));

    public static ObsRequest RemoveSceneItem(string sceneName, int sceneItemId) =>
        SceneItem("RemoveSceneItem", sceneName, sceneItemId);

    public static ObsRequest SourceFilterEnabled(
        string sourceName,
        string filterName,
        bool enabled
    ) =>
        new(
            "SetSourceFilterEnabled",
            new Dictionary<string, object?>
            {
                ["sourceName"] = sourceName,
                ["filterName"] = filterName,
                ["filterEnabled"] = enabled,
            }
        );

    /// <summary>Changes only the settings given; every other setting of the input keeps its value.</summary>
    public static ObsRequest InputSettings(
        string inputName,
        IReadOnlyDictionary<string, object?> settings
    ) =>
        new(
            "SetInputSettings",
            new Dictionary<string, object?>
            {
                ["inputName"] = inputName,
                ["inputSettings"] = settings,
                ["overwrite"] = false,
            }
        );

    private static ObsRequest SceneItem(
        string requestType,
        string sceneName,
        int sceneItemId,
        params (string Key, object? Value)[] fields
    )
    {
        Dictionary<string, object?> data = new()
        {
            ["sceneName"] = sceneName,
            ["sceneItemId"] = sceneItemId,
        };
        foreach ((string key, object? value) in fields)
            data[key] = value;
        return new(requestType, data);
    }
}
