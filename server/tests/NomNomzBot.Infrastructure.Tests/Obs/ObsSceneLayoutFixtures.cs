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

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// The one shared set of obs-websocket v5 answers for the scene-layout tests, in the field names of the protocol
/// reference (GetSceneList, GetVideoSettings, GetSceneItemList, GetGroupSceneItemList). Two scenes: "Main" holds a
/// webcam with a crop, a browser source "Pop" inside a bounding box, and a group; "Ending" holds a hidden "Logo".
/// </summary>
internal static class ObsSceneLayoutFixtures
{
    public const string SceneList =
        """[{"sceneIndex":0,"sceneName":"Ending","sceneUuid":"u-ending"},{"sceneIndex":1,"sceneName":"Main","sceneUuid":"u-main"}]""";

    public const string MainItems = """
        [
          {"sceneItemId":1,"sceneItemIndex":0,"sourceName":"Webcam","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"dshow_input","isGroup":null,"sceneItemEnabled":true,"sceneItemLocked":true,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":1500.5,"positionY":760,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":10,"cropRight":0,"cropBottom":20,"sourceWidth":400,"sourceHeight":330,"width":400,"height":300}},
          {"sceneItemId":2,"sceneItemIndex":1,"sourceName":"Pop","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"browser_source","isGroup":null,"sceneItemEnabled":true,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_ADDITIVE",
           "sceneItemTransform":{"positionX":100,"positionY":200,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_SCALE_INNER","boundsAlignment":0,"boundsWidth":640,"boundsHeight":360,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":1920,"sourceHeight":1080,"width":640,"height":360}},
          {"sceneItemId":3,"sceneItemIndex":2,"sourceName":"Overlay Group","sourceType":"OBS_SOURCE_TYPE_SCENE","inputKind":null,"isGroup":true,"sceneItemEnabled":true,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":0,"positionY":0,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":0,"boundsHeight":0,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":1920,"sourceHeight":1080,"width":1920,"height":1080}}
        ]
        """;

    public const string OverlayGroupItems = """
        [
          {"sceneItemId":4,"sceneItemIndex":0,"sourceName":"Chat","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"browser_source","isGroup":null,"sceneItemEnabled":true,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":10,"positionY":20,"scaleX":0.5,"scaleY":0.5,"rotation":15.5,"alignment":9,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":800,"sourceHeight":600,"width":400,"height":300}},
          {"sceneItemId":5,"sceneItemIndex":1,"sourceName":"Alerts","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"browser_source","isGroup":null,"sceneItemEnabled":false,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":30,"positionY":40,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":300,"sourceHeight":100,"width":300,"height":100}}
        ]
        """;

    public const string EndingItems = """
        [
          {"sceneItemId":1,"sceneItemIndex":0,"sourceName":"Logo","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"image_source","isGroup":null,"sceneItemEnabled":false,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":860,"positionY":440,"scaleX":2,"scaleY":2,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":100,"sourceHeight":100,"width":200,"height":200}}
        ]
        """;

    /// <summary>The bot widget "Pop" shows: its address names it, beside the overlay token.</summary>
    public static readonly Guid PopWidget = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");

    public const string OverlayToken = "fixture-overlay-token";

    // Pop shows a bot widget, Chat a page elsewhere, and Alerts a local file with no address.
    private static string SettingsOf(ObsRequest request) =>
        request.RequestData?["inputName"] switch
        {
            "Pop" =>
                $$"""{"url":"https://nomnomz.bot/overlay?widgetId={{PopWidget}}&token={{OverlayToken}}","width":1920,"height":1080}""",
            "Chat" => """{"url":"https://chat.example.com/overlay/chat","width":800}""",
            _ => """{"is_local_file":true,"local_file":"C:/alerts.html"}""",
        };

    /// <summary>A fake OBS: answers the layout reads from the fixture and refuses everything else.</summary>
    public static ObsResponse Answer(ObsRequest request) =>
        request.RequestType switch
        {
            "GetSceneList" => Ok(("currentProgramSceneName", "Main"), ("scenes", SceneList)),
            "GetVideoSettings" => new(
                true,
                new Dictionary<string, object?>
                {
                    ["baseWidth"] = 1920d,
                    ["baseHeight"] = 1080d,
                    ["outputWidth"] = 1280d,
                    ["outputHeight"] = 720d,
                },
                null
            ),
            "GetSceneItemList" => Ok(("sceneItems", ItemsOf(request))),
            "GetGroupSceneItemList" => Ok(("sceneItems", GroupItemsOf(request))),
            "GetInputSettings" => Ok(("inputSettings", SettingsOf(request))),
            _ => new(false, null, "unexpected request " + request.RequestType),
        };

    private static ObsResponse Ok(params (string Key, object? Value)[] fields) =>
        new(true, fields.ToDictionary(f => f.Key, f => f.Value), null);

    private static string ItemsOf(ObsRequest request) =>
        request.RequestData?["sceneName"] switch
        {
            "Main" => MainItems,
            "Ending" => EndingItems,
            _ => "[]",
        };

    private static string GroupItemsOf(ObsRequest request) =>
        request.RequestData?["sceneName"] switch
        {
            "Overlay Group" => OverlayGroupItems,
            _ => "[]",
        };
}
