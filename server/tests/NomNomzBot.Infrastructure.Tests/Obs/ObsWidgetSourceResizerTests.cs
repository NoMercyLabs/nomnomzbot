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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

public sealed class ObsWidgetSourceResizerTests
{
    private static readonly Guid Broadcaster = Guid.NewGuid();

    private static ObsWidgetWork Work() =>
        new(
            TimeProvider.System,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<ObsWidgetWork>.Instance
        );

    // Live 2026-12-08: a save took 16 seconds, because it waited for OBS before the overlay got the new settings.
    [Fact]
    public async Task A_save_does_not_wait_for_OBS_and_three_quick_saves_resize_to_the_first_and_the_last_size()
    {
        Guid widgetId = Guid.NewGuid();
        IObsControlService obs = Substitute.For<IObsControlService>();
        TaskCompletionSource<Result<IReadOnlyList<ObsBrowserSourceDto>>> slow = new();
        TaskCompletionSource lastResize = new();
        List<object?> widths = [];
        obs.GetBrowserSourcesAsync(Broadcaster, Arg.Any<CancellationToken>()).Returns(slow.Task);
        obs.RequestAsync(Broadcaster, Arg.Any<ObsRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                ObsRequest request = call.Arg<ObsRequest>();
                if (request.RequestType == "SetInputSettings")
                {
                    object? width = (
                        (IReadOnlyDictionary<string, object?>)request.RequestData!["inputSettings"]!
                    )["width"];
                    widths.Add(width);
                    if (width is 500)
                        lastResize.SetResult();
                }
                return Result.Failure<ObsResponse>("unused");
            });
        ObsWidgetSourceResizer resizer = new(obs, Work());

        await resizer.HandleAsync(Changed(widgetId, 300, 100)).WaitAsync(TimeSpan.FromSeconds(10));
        await resizer.HandleAsync(Changed(widgetId, 400, 100)).WaitAsync(TimeSpan.FromSeconds(10));
        await resizer.HandleAsync(Changed(widgetId, 500, 100)).WaitAsync(TimeSpan.FromSeconds(10));
        widths.Should().BeEmpty();

        slow.SetResult(
            Result.Success<IReadOnlyList<ObsBrowserSourceDto>>([
                new("Chat", $"https://bot.test/overlay?widgetId={widgetId}&token=t", true, true),
            ])
        );
        await lastResize.Task.WaitAsync(TimeSpan.FromSeconds(10));
        widths.Should().Equal(300, 500);
    }

    [Fact]
    public async Task A_new_design_size_resizes_only_the_sources_of_that_widget()
    {
        Guid widgetId = Guid.NewGuid();
        IObsControlService obs = Substitute.For<IObsControlService>();
        List<ObsRequest> sent = [];
        obs.GetBrowserSourcesAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ObsBrowserSourceDto>>([
                    new(
                        "Now Playing",
                        $"https://bot.test/overlay?widgetId={widgetId}&token=t",
                        true,
                        true
                    ),
                    new(
                        "Other",
                        $"https://bot.test/overlay?widgetId={Guid.NewGuid()}&token=t",
                        true,
                        true
                    ),
                ])
            );
        obs.RequestAsync(Broadcaster, Arg.Do<ObsRequest>(sent.Add), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ObsResponse>("unused"));

        await new ObsWidgetSourceResizer(obs, Work()).HandleAsync(Changed(widgetId, 825, 375));

        List<ObsRequest> resizes = sent.Where(r => r.RequestType == "SetInputSettings").ToList();
        resizes.Should().ContainSingle();
        resizes[0].RequestData!["inputName"].Should().Be("Now Playing");
        IReadOnlyDictionary<string, object?> size =
            (IReadOnlyDictionary<string, object?>)resizes[0].RequestData!["inputSettings"]!;
        size["width"].Should().Be(825);
        size["height"].Should().Be(375);
    }

    [Fact]
    public async Task A_resize_keeps_the_anchor_point_in_the_scene_and_never_changes_the_scale()
    {
        Guid widgetId = Guid.NewGuid();
        IObsControlService obs = Substitute.For<IObsControlService>();
        List<ObsRequest> sent = [];
        obs.GetBrowserSourcesAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ObsBrowserSourceDto>>([
                    new(
                        "Chat",
                        $"https://bot.test/overlay?widgetId={widgetId}&token=t",
                        true,
                        true
                    ),
                ])
            );
        obs.GetScenesAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<ObsSceneDto>>([new("Main", true)]));
        obs.GetSceneItemListAsync(Broadcaster, "Main", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<ObsSceneItemDto>>([new(7, "Chat", true, false)]));
        obs.RequestAsync(Broadcaster, Arg.Any<ObsRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                ObsRequest request = call.Arg<ObsRequest>();
                sent.Add(request);
                return request.RequestType switch
                {
                    "GetVideoSettings" => Result.Success(
                        new ObsResponse(
                            true,
                            new Dictionary<string, object?>
                            {
                                ["baseWidth"] = 1920.0,
                                ["baseHeight"] = 1080.0,
                            },
                            null
                        )
                    ),
                    "GetSceneItemTransform" => Result.Success(
                        new ObsResponse(
                            true,
                            new Dictionary<string, object?>
                            {
                                ["sceneItemTransform"] =
                                    "{\"positionX\":100,\"positionY\":920,\"scaleX\":1,\"scaleY\":1,\"rotation\":0,\"alignment\":5,\"cropLeft\":0,\"cropRight\":0,\"cropTop\":0,\"cropBottom\":0,\"sourceWidth\":400,\"sourceHeight\":160,\"boundsType\":\"OBS_BOUNDS_NONE\"}",
                            },
                            null
                        )
                    ),
                    _ => Result.Success(new ObsResponse(true, null, null)),
                };
            });

        await new ObsWidgetSourceResizer(obs, Work()).HandleAsync(
            new()
            {
                BroadcasterId = Broadcaster,
                WidgetId = widgetId,
                Settings = new Dictionary<string, object>
                {
                    ["designWidth"] = 400,
                    ["designHeight"] = 400,
                    ["anchor"] = "bottom-left",
                },
            }
        );

        // On screen the box is 400x160 with its bottom at y=1080. Growing to 400 px high from the bottom-left point
        // means the top moves up: position y = 1080 - 400 = 680. The item stays at scale 1 with no bounds.
        ObsRequest move = sent.Single(r => r.RequestType == "SetSceneItemTransform");
        IReadOnlyDictionary<string, object?> transform =
            (IReadOnlyDictionary<string, object?>)move.RequestData!["sceneItemTransform"]!;
        transform["positionX"].Should().Be(100.0);
        transform["positionY"].Should().Be(680.0);
        transform["scaleX"].Should().Be(1.0);
        transform["scaleY"].Should().Be(1.0);
        transform["boundsType"].Should().Be("OBS_BOUNDS_NONE");
    }

    private static string TransformJson(
        double x,
        double y,
        double scale = 1,
        double rotation = 0,
        string bounds = "OBS_BOUNDS_NONE",
        double scaleX = double.NaN,
        double sourceWidth = 400,
        double sourceHeight = 160,
        double boundsWidth = 0,
        double boundsHeight = 0
    ) =>
        FormattableString.Invariant(
            $"{{\"positionX\":{x},\"positionY\":{y},\"scaleX\":{(double.IsNaN(scaleX) ? scale : scaleX)},\"scaleY\":{scale},\"rotation\":{rotation},\"alignment\":5,\"cropLeft\":0,\"cropRight\":0,\"cropTop\":0,\"cropBottom\":0,\"sourceWidth\":{sourceWidth},\"sourceHeight\":{sourceHeight},\"boundsType\":\"{bounds}\",\"boundsWidth\":{boundsWidth},\"boundsHeight\":{boundsHeight}}}"
        );

    private sealed class Rig
    {
        public Guid WidgetId = Guid.NewGuid();
        public IObsControlService Obs = Substitute.For<IObsControlService>();
        public List<ObsRequest> Sent = [];
        public bool VideoSettingsFail;
        public (double Width, double Height) Canvas = (1920, 1080);
        public HashSet<string> TransformFailScenes = [];

        // Group name -> the transform of the "Chat" item inside it. A scene's own item list does not show these.
        public Dictionary<string, string> Groups = [];

        public Rig(
            Dictionary<string, string> sceneTransforms,
            bool bridgeUp = true,
            bool sourcePresent = true
        )
        {
            if (bridgeUp)
                Obs.GetBrowserSourcesAsync(Broadcaster, Arg.Any<CancellationToken>())
                    .Returns(
                        Result.Success<IReadOnlyList<ObsBrowserSourceDto>>(
                            sourcePresent
                                ?
                                [
                                    new(
                                        "Chat",
                                        $"https://bot.test/overlay?widgetId={WidgetId}&token=t",
                                        true,
                                        true
                                    ),
                                ]
                                : []
                        )
                    );
            else
                Obs.GetBrowserSourcesAsync(Broadcaster, Arg.Any<CancellationToken>())
                    .Returns(Result.Failure<IReadOnlyList<ObsBrowserSourceDto>>("down"));
            Obs.GetScenesAsync(Broadcaster, Arg.Any<CancellationToken>())
                .Returns(
                    Result.Success<IReadOnlyList<ObsSceneDto>>(
                        sceneTransforms.Keys.Select((n, i) => new ObsSceneDto(n, i == 0)).ToList()
                    )
                );
            foreach (string scene in sceneTransforms.Keys)
                Obs.GetSceneItemListAsync(Broadcaster, scene, Arg.Any<CancellationToken>())
                    .Returns(
                        Result.Success<IReadOnlyList<ObsSceneItemDto>>([
                            new(scene.Length, "Chat", true, false),
                        ])
                    );
            Obs.RequestAsync(Broadcaster, Arg.Any<ObsRequest>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    ObsRequest request = call.Arg<ObsRequest>();
                    Sent.Add(request);
                    if (request.RequestType == "GetVideoSettings")
                        return VideoSettingsFail switch
                        {
                            true => Result.Failure<ObsResponse>("no"),
                            false => Result.Success(
                                new ObsResponse(
                                    true,
                                    new Dictionary<string, object?>
                                    {
                                        ["baseWidth"] = Canvas.Width,
                                        ["baseHeight"] = Canvas.Height,
                                    },
                                    null
                                )
                            ),
                        };
                    if (request.RequestType == "GetGroupList")
                        return Answer("groups", JsonSerializer.Serialize(Groups.Keys));
                    if (request.RequestType == "GetGroupSceneItemList")
                        return Answer(
                            "sceneItems",
                            "[{\"sceneItemId\":3,\"sourceName\":\"Chat\",\"sceneItemEnabled\":true}]"
                        );
                    if (request.RequestType == "GetSceneItemTransform")
                    {
                        string scene = (string)request.RequestData!["sceneName"]!;
                        if (Groups.TryGetValue(scene, out string? grouped))
                            return Answer("sceneItemTransform", grouped);
                        return TransformFailScenes.Contains(scene) switch
                        {
                            true => Result.Failure<ObsResponse>("no"),
                            false => Result.Success(
                                new ObsResponse(
                                    true,
                                    new Dictionary<string, object?>
                                    {
                                        ["sceneItemTransform"] = sceneTransforms[scene],
                                    },
                                    null
                                )
                            ),
                        };
                    }

                    return Result.Success(new ObsResponse(true, null, null));
                });
        }

        private static Result<ObsResponse> Answer(string key, string json) =>
            Result.Success(
                new ObsResponse(true, new Dictionary<string, object?> { [key] = json }, null)
            );

        public ObsWidgetSourceResizer.Outcome Outcome;

        public async Task RunAsync(
            string anchor = "bottom-left",
            int designWidth = 400,
            bool keepSourceWidth = false
        )
        {
            Outcome = await new ObsWidgetSourceResizer(Obs, Work()).ResizeAsync(
                new()
                {
                    BroadcasterId = Broadcaster,
                    WidgetId = WidgetId,
                    Settings = new Dictionary<string, object>
                    {
                        ["designWidth"] = designWidth,
                        ["designHeight"] = 400,
                        ["anchor"] = anchor,
                        ["keepSourceWidth"] = keepSourceWidth,
                    },
                }
            );
        }

        public List<ObsRequest> Of(string type) => Sent.Where(r => r.RequestType == type).ToList();

        public (double X, double Y) MovedTo(string scene)
        {
            IReadOnlyDictionary<string, object?> t = TransformSent(scene);
            return ((double)t["positionX"]!, (double)t["positionY"]!);
        }

        public IReadOnlyDictionary<string, object?> TransformSent(string scene) =>
            (IReadOnlyDictionary<string, object?>)
                Of("SetSceneItemTransform")
                    .Single(r => (string)r.RequestData!["sceneName"]! == scene)
                    .RequestData!["sceneItemTransform"]!;

        public IReadOnlyDictionary<string, object?> InputSettings() =>
            (IReadOnlyDictionary<string, object?>)
                Of("SetInputSettings").Single().RequestData!["inputSettings"]!;

        public (int W, int H) InputSize()
        {
            IReadOnlyDictionary<string, object?> s = InputSettings();
            return ((int)s["width"]!, (int)s["height"]!);
        }
    }

    [Fact]
    public async Task With_several_scenes_the_smallest_size_wins_and_each_scene_keeps_its_own_anchor()
    {
        // Scene A: box 920..1080 at the bottom-left (100, 920): 1080 px above its bottom point, so 400 fits.
        // Scene B: box 200..360 at (50, 200): only 360 px above its bottom point, so at most 360 px high.
        Rig rig = new(new() { ["A"] = TransformJson(100, 920), ["B"] = TransformJson(50, 200) });

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.Resized);
        rig.InputSize().H.Should().Be(360);
        rig.Of("SetSceneItemTransform").Should().HaveCount(2);
        // Alignment 5 is top-left, so a box bottom is position + height, and it must not move.
        rig.MovedTo("A").Should().Be((100d, 1080d - 360));
        rig.MovedTo("B").Should().Be((50d, 0d));
    }

    // A full-width bar spans whatever width the streamer gave the source: a save sets the height only, and the
    // anchor is kept with the width the source has now (400), not the design width (900).
    [Fact]
    public async Task A_full_width_overlay_keeps_the_source_width_and_only_gets_its_height()
    {
        Rig rig = new(new() { ["A"] = TransformJson(100, 920) });

        await rig.RunAsync("bottom-right", designWidth: 900, keepSourceWidth: true);

        IReadOnlyDictionary<string, object?> size =
            (IReadOnlyDictionary<string, object?>)
                rig.Of("SetInputSettings").Single().RequestData!["inputSettings"]!;
        size.Should().NotContainKey("width");
        size["height"].Should().Be(400);
        rig.MovedTo("A").X.Should().Be(100);
    }

    [Fact]
    public async Task With_the_bridge_down_the_outcome_is_page_only_and_OBS_is_not_written_to()
    {
        Rig rig = new(new() { ["A"] = TransformJson(0, 0) }, bridgeUp: false);

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.PageOnly);
        rig.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task No_source_for_the_widget_is_reported_and_nothing_is_written()
    {
        Rig rig = new(new() { ["A"] = TransformJson(0, 0) }, sourcePresent: false);

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.NoSource);
        rig.Of("SetInputSettings").Should().BeEmpty();
        rig.Of("SetSceneItemTransform").Should().BeEmpty();
    }

    // On screen the box is 400x160 with its bottom at 1160; at 400x400 the same bottom puts the top at 760.
    [Fact]
    public async Task An_item_inside_a_group_keeps_its_anchor_point_too()
    {
        Rig rig = new(new()) { Groups = new() { ["Overlays"] = TransformJson(100, 1000) } };

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.Resized);
        rig.InputSize().Should().Be((400, 400));
        rig.MovedTo("Overlays").Should().Be((100d, 760d));
    }

    // Positions inside a group are measured from the group, not from the canvas, so 0 is no edge there. The box
    // is 400x160 at the top of the group; growing to 400x400 from its bottom puts the top 240 px above 0.
    [Fact]
    public async Task A_grouped_item_is_not_cut_off_at_the_canvas_edge()
    {
        Rig rig = new(new()) { Groups = new() { ["Overlays"] = TransformJson(0, 0, 1) } };

        await rig.RunAsync();

        rig.InputSize().Should().Be((400, 400));
        rig.MovedTo("Overlays").Should().Be((0d, -240d));
    }

    // Live 2026-12-10: the Media Share source was 427x260, stretched 6x by a bounding box to the 2560x1440 canvas,
    // and "the whole overlay is pixelated". A stretched source is made the size it is drawn at, shown at scale 1
    // with no bounds, and its box does not move.
    [Theory]
    [InlineData("OBS_BOUNDS_STRETCH")]
    [InlineData("OBS_BOUNDS_SCALE_INNER")]
    public async Task A_source_stretched_by_a_bounding_box_is_made_its_drawn_size_and_shown_unscaled(
        string bounds
    )
    {
        Rig rig = new(
            new()
            {
                ["Main"] = TransformJson(
                    0,
                    0,
                    bounds: bounds,
                    sourceWidth: 427,
                    sourceHeight: 260,
                    boundsWidth: 2560,
                    boundsHeight: 1440
                ),
            }
        )
        {
            Canvas = (2560, 1440),
        };

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.Resized);
        rig.InputSize().Should().Be((2560, 1440));
        rig.MovedTo("Main").Should().Be((0d, 0d));
        IReadOnlyDictionary<string, object?> transform = rig.TransformSent("Main");
        transform["scaleX"].Should().Be(1.0);
        transform["scaleY"].Should().Be(1.0);
        transform["boundsType"].Should().Be("OBS_BOUNDS_NONE");
    }

    [Fact]
    public async Task A_source_scaled_up_without_bounds_is_made_its_drawn_size_and_its_box_stays_put()
    {
        // 400x160 at scale 2 is drawn 800x320 at (100, 760): its bottom is the canvas bottom.
        Rig rig = new(new() { ["Main"] = TransformJson(100, 760, scale: 2) });

        await rig.RunAsync();

        rig.InputSize().Should().Be((800, 320));
        rig.MovedTo("Main").Should().Be((100d, 760d));
        rig.TransformSent("Main")["scaleX"].Should().Be(1.0);
    }

    [Fact]
    public async Task On_a_1440p_canvas_the_design_size_is_scaled_by_the_canvas_height_over_1080()
    {
        Rig rig = new(new() { ["Main"] = TransformJson(100, 1280) }) { Canvas = (2560, 1440) };

        await rig.RunAsync();

        rig.InputSize().Should().Be((533, 533));
        rig.MovedTo("Main").Should().Be((100d, 1440d - 533));
        ((string)rig.InputSettings()["url"]!).Should().EndWith("&canvasHeight=1440");
    }

    [Theory]
    [InlineData("rotated")]
    [InlineData("flipped")]
    public async Task An_unsupported_item_is_skipped_while_the_other_scenes_still_move(string kind)
    {
        string bad = kind switch
        {
            "rotated" => TransformJson(0, 0, rotation: 90),
            _ => TransformJson(0, 0, scaleX: -1),
        };
        Rig rig = new(new() { ["Bad"] = bad, ["Good"] = TransformJson(100, 920) });

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.ResizedSomeSkipped);
        rig.Of("SetSceneItemTransform").Should().ContainSingle();
        rig.MovedTo("Good").Y.Should().Be(680);
        rig.InputSize().Should().Be((400, 400));
    }

    [Fact]
    public async Task When_the_canvas_cannot_be_read_the_plain_size_is_sent_and_nothing_moves()
    {
        Rig rig = new(new() { ["A"] = TransformJson(100, 920) }) { VideoSettingsFail = true };

        await rig.RunAsync();

        rig.Outcome.Should().Be(ObsWidgetSourceResizer.Outcome.Resized);
        rig.InputSize().Should().Be((400, 400));
        rig.Of("SetSceneItemTransform").Should().BeEmpty();
    }

    [Fact]
    public async Task When_the_transform_cannot_be_read_the_plain_size_is_sent_and_nothing_moves()
    {
        Rig rig = new(new() { ["A"] = TransformJson(100, 1000) }) { TransformFailScenes = ["A"] };

        await rig.RunAsync();

        rig.InputSize().Should().Be((400, 400));
        rig.Of("SetSceneItemTransform").Should().BeEmpty();
    }

    [Fact]
    public async Task Settings_without_a_design_size_leave_OBS_alone()
    {
        IObsControlService obs = Substitute.For<IObsControlService>();

        await new ObsWidgetSourceResizer(obs, Work()).HandleAsync(
            new()
            {
                BroadcasterId = Broadcaster,
                WidgetId = Guid.NewGuid(),
                Settings = new Dictionary<string, object>(),
            }
        );

        await obs.DidNotReceiveWithAnyArgs().GetBrowserSourcesAsync(default);
    }

    private static WidgetSettingsChangedEvent Changed(Guid widgetId, int width, int height) =>
        new()
        {
            BroadcasterId = Broadcaster,
            WidgetId = widgetId,
            Settings = new Dictionary<string, object>
            {
                ["designWidth"] = width,
                ["designHeight"] = height,
            },
        };
}
