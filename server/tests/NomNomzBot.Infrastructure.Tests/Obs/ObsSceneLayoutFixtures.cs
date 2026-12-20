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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NSubstitute;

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
            "GetSourceFilterList" => Ok(("filters", FiltersOf(request))),
            "GetSceneCollectionList" => Ok(
                ("currentSceneCollectionName", "Stream"),
                ("sceneCollections", """["Stream","Just chatting"]""")
            ),
            _ => new(false, null, "unexpected request " + request.RequestType),
        };

    /// <summary>
    /// The "Ending" scene with two color sources added: "Backdrop" (<c>color_source_v3</c>) and "Banner"
    /// (<c>color_source</c>). Their settings hold the color as OBS stores it, an unsigned ABGR integer.
    /// </summary>
    public const string EndingWithColorItems = """
        [
          {"sceneItemId":1,"sceneItemIndex":0,"sourceName":"Logo","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"image_source","isGroup":null,"sceneItemEnabled":false,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":860,"positionY":440,"scaleX":2,"scaleY":2,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":100,"sourceHeight":100,"width":200,"height":200}},
          {"sceneItemId":2,"sceneItemIndex":1,"sourceName":"Backdrop","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"color_source_v3","isGroup":null,"sceneItemEnabled":true,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":0,"positionY":0,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":1920,"sourceHeight":1080,"width":1920,"height":1080}},
          {"sceneItemId":3,"sceneItemIndex":2,"sourceName":"Banner","sourceType":"OBS_SOURCE_TYPE_INPUT","inputKind":"color_source","isGroup":null,"sceneItemEnabled":true,"sceneItemLocked":false,"sceneItemBlendMode":"OBS_BLEND_NORMAL",
           "sceneItemTransform":{"positionX":100,"positionY":50,"scaleX":1,"scaleY":1,"rotation":0,"alignment":5,"boundsType":"OBS_BOUNDS_NONE","boundsAlignment":0,"boundsWidth":1,"boundsHeight":1,"cropLeft":0,"cropTop":0,"cropRight":0,"cropBottom":0,"sourceWidth":640,"sourceHeight":120,"width":640,"height":120}}
        ]
        """;

    // Backdrop: opaque ABGR 0xFF8040C0, which is the CSS color #c04080. Banner: half-transparent red, 0x800000FF.
    private const string BackdropSettings = """{"color":4286595264,"height":1080,"width":1920}""";
    private const string BannerSettings = """{"color":2147483903,"height":120,"width":640}""";

    /// <summary>The fixture, except that "Ending" also holds the two color sources.</summary>
    public static ObsResponse AnswerWithColorSources(ObsRequest request) =>
        (request.RequestType, request.RequestData?.Values.FirstOrDefault()) switch
        {
            ("GetSceneItemList", "Ending") => Ok(("sceneItems", EndingWithColorItems)),
            ("GetInputSettings", "Backdrop") => Ok(("inputSettings", BackdropSettings)),
            ("GetInputSettings", "Banner") => Ok(("inputSettings", BannerSettings)),
            _ => Answer(request),
        };

    /// <summary>The webcam carries two filters (one off) and the "Main" scene one; every other source none.</summary>
    public const string WebcamFilters = """
        [
          {"filterEnabled":true,"filterIndex":0,"filterKind":"color_key_filter_v2","filterName":"Green screen","filterSettings":{"similarity":420}},
          {"filterEnabled":false,"filterIndex":1,"filterKind":"sharpness_filter_v2","filterName":"Sharpen","filterSettings":{}}
        ]
        """;

    private static string FiltersOf(ObsRequest request) =>
        request.RequestData?["sourceName"] switch
        {
            "Webcam" => WebcamFilters,
            "Main" =>
                """[{"filterEnabled":true,"filterIndex":0,"filterKind":"color_filter_v2","filterName":"Warm","filterSettings":{}}]""",
            _ => "[]",
        };

    /// <summary>
    /// A fake OBS transport over <paramref name="answer"/> (the fixture by default): single requests and batches
    /// both answer per request, every request is recorded in <paramref name="requests"/>, and a halting batch stops
    /// after the first refused request, as obs-websocket does.
    /// </summary>
    public static IObsTransport Transport(
        List<ObsRequest> requests,
        Func<ObsRequest, ObsResponse>? answer = null
    )
    {
        Func<ObsRequest, ObsResponse> reply = answer ?? Answer;
        IObsTransport transport = Substitute.For<IObsTransport>();
        transport
            .SendAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ObsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                ObsRequest request = call.ArgAt<ObsRequest>(2);
                requests.Add(request);
                return Task.FromResult(Result.Success(reply(request)));
            });
        transport
            .SendBatchAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ObsRequestBatch>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                ObsRequestBatch batch = call.ArgAt<ObsRequestBatch>(2);
                List<ObsResponse> responses = [];
                foreach (ObsRequest request in batch.Requests)
                {
                    requests.Add(request);
                    ObsResponse response = reply(request);
                    responses.Add(response);
                    if (batch.HaltOnFailure && !response.Ok)
                        break;
                }
                return Task.FromResult(Result.Success<IReadOnlyList<ObsResponse>>(responses));
            });
        return transport;
    }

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
