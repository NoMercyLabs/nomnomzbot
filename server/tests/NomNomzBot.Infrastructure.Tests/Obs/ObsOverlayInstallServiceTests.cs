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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Obs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the one-call overlay install against a fake OBS that keeps its own scenes, inputs and scene items. Only
/// the OBS transport is faked: the real control service builds every request, so each case asserts the exact
/// request types and payloads OBS received, in order, and the per-overlay result the caller gets back.
/// </summary>
public sealed class ObsOverlayInstallServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000fa01");
    private const string Origin = "https://bot.example.test";
    private const string Nested = "NomNomzBot overlays";

    private sealed class FakeObs
    {
        public List<ObsRequest> Requests { get; } = [];
        public List<string> Scenes { get; } = ["Main"];
        public Dictionary<string, Dictionary<string, object?>> Inputs { get; } = [];

        /// <summary>The kind OBS lists for an input; an input not named here is a browser source.</summary>
        public Dictionary<string, string> Kinds { get; } = [];
        public Dictionary<string, List<string>> Items { get; } = [];
        public string? FailInputNamed { get; set; }
        public bool SourceActive { get; set; } = true;
        public bool SourceShowing { get; set; } = true;
        public bool StudioMode { get; set; } = true;

        /// <summary>The canvas OBS reports; null makes GetVideoSettings fail, so no size is scaled.</summary>
        public (int Width, int Height)? Canvas { get; set; }

        public ObsResponse Answer(ObsRequest request)
        {
            Requests.Add(request);
            IReadOnlyDictionary<string, object?> data =
                request.RequestData ?? new Dictionary<string, object?>();
            switch (request.RequestType)
            {
                case "GetSceneList":
                    return Ok(
                        ("currentProgramSceneName", "Main"),
                        (
                            "scenes",
                            JsonSerializer.Serialize(Scenes.Select(s => new { sceneName = s }))
                        )
                    );
                case "CreateScene":
                    Scenes.Add((string)data["sceneName"]!);
                    return Ok();
                case "GetInputList":
                    return Ok(
                        (
                            "inputs",
                            JsonSerializer.Serialize(
                                Inputs.Keys.Select(n => new
                                {
                                    inputName = n,
                                    inputKind = Kinds.GetValueOrDefault(n, "browser_source"),
                                })
                            )
                        )
                    );
                case "GetInputSettings":
                    if (
                        !Inputs.TryGetValue(
                            (string)data["inputName"]!,
                            out Dictionary<string, object?>? stored
                        )
                    )
                        return new(false, null, "No such input");
                    return Ok(("inputSettings", JsonSerializer.Serialize(stored)));
                case "CreateInput":
                    if ((string)data["inputName"]! == FailInputNamed)
                        return new(false, null, "Input could not be created");
                    Inputs[(string)data["inputName"]!] =
                        (Dictionary<string, object?>)data["inputSettings"]!;
                    ItemsOf((string)data["sceneName"]!).Add((string)data["inputName"]!);
                    return Ok();
                case "SetInputSettings":
                    Inputs[(string)data["inputName"]!] =
                        (Dictionary<string, object?>)data["inputSettings"]!;
                    return Ok();
                case "GetSceneItemList":
                    return Ok(
                        (
                            "sceneItems",
                            JsonSerializer.Serialize(
                                ItemsOf((string)data["sceneName"]!)
                                    .Select(
                                        (n, i) =>
                                            new
                                            {
                                                sceneItemId = i + 1,
                                                sourceName = n,
                                                sceneItemEnabled = true,
                                                sceneItemLocked = false,
                                            }
                                    )
                            )
                        )
                    );
                case "GetSourceActive":
                    return Ok(("videoActive", SourceActive), ("videoShowing", SourceShowing));
                case "GetStudioModeEnabled":
                    return Ok(("studioModeEnabled", StudioMode));
                case "CreateSceneItem":
                    ItemsOf((string)data["sceneName"]!).Add((string)data["sourceName"]!);
                    return Ok(("sceneItemId", 9d));
                case "GetVideoSettings" when Canvas is { } canvas:
                    return Ok(
                        ("baseWidth", (double)canvas.Width),
                        ("baseHeight", (double)canvas.Height)
                    );
                case "SetSceneItemTransform":
                    return Ok();
                default:
                    return new(false, null, $"unexpected {request.RequestType}");
            }
        }

        private List<string> ItemsOf(string scene)
        {
            if (!Items.TryGetValue(scene, out List<string>? list))
                Items[scene] = list = [];
            return list;
        }

        private static ObsResponse Ok(params (string Key, object? Value)[] data) =>
            new(true, data.ToDictionary(d => d.Key, d => d.Value), null);
    }

    private static (ObsOverlayInstallService Service, FakeObs Obs) Build(
        bool connected = true,
        FakeObs? obs = null,
        bool chatBoxHasSize = true
    )
    {
        FakeObs fake = obs ?? new FakeObs();
        IObsTransport transport = Substitute.For<IObsTransport>();
        transport
            .SendAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ObsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Task.FromResult(
                    connected switch
                    {
                        true => Result.Success(fake.Answer(ci.ArgAt<ObsRequest>(2))),
                        false => Result.Failure<ObsResponse>(
                            "OBS is not connected.",
                            "OBS_NOT_CONNECTED"
                        ),
                    }
                )
            );

        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .EnsureSystemWidgetAsync(
                Channel.ToString(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                string key = ci.ArgAt<string>(1);
                ObsBrowserSource setup =
                    key == "audio" ? new(1, 1, true, false) : new(1920, 1080, false, false);
                return Task.FromResult(
                    Result.Success(
                        new WidgetDetail(
                            Guid.CreateVersion7(),
                            key == "audio" ? "Bot Audio" : "Alerts",
                            null,
                            "vue",
                            "",
                            true,
                            $"http://localhost:8080/overlay?widgetId={SystemWidgetId(key)}&token=SECRET-{key}",
                            null,
                            null,
                            [],
                            [],
                            null,
                            null,
                            DateTime.UtcNow,
                            DateTime.UtcNow,
                            false,
                            false,
                            false,
                            setup
                        )
                    )
                );
            });

        widgets
            .GetAsync(Channel.ToString(), ChatBoxId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(
                    Result.Success(
                        new WidgetDetail(
                            ChatBoxId,
                            "Chat Box",
                            null,
                            "vue",
                            "",
                            true,
                            $"http://localhost:8080/overlay?widgetId={ChatBoxId}&token=SECRET-chat",
                            null,
                            null,
                            [],
                            [],
                            null,
                            null,
                            DateTime.UtcNow,
                            DateTime.UtcNow,
                            false,
                            false,
                            false,
                            chatBoxHasSize ? new ObsBrowserSource(400, 600, false, false) : null
                        )
                    )
                )
            );

        return (new ObsOverlayInstallService(new ObsControlService(transport), widgets), fake);
    }

    private static readonly Guid ChatBoxId = Guid.Parse("0192a000-0000-7000-8000-00000000c0b0");
    private static readonly Guid AlertsId = Guid.Parse("0192a000-0000-7000-8000-00000000a1e0");
    private static readonly Guid AudioId = Guid.Parse("0192a000-0000-7000-8000-00000000a0d0");

    // The bot's own overlay address always names its widget by id.
    private static Guid SystemWidgetId(string key) => key == "audio" ? AudioId : AlertsId;

    private static string Type(ObsRequest r) => r.RequestType;

    [Fact]
    public async Task A_widget_without_a_size_keeps_the_size_its_source_has_when_it_is_added_again()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build(chatBoxHasSize: false);
        ObsOverlayPlacement placement = new(ChatBoxId.ToString(), "Main", null);

        await service.PlaceAsync(Channel, [placement], Origin);
        obs.Inputs["Chat Box"]["width"].Should().Be(1920);
        await service.PlaceAsync(Channel, [placement], Origin);

        // The second write is a merge (overwrite = false): what it does not name, OBS keeps.
        obs.Inputs["Chat Box"].Keys.Should().BeEquivalentTo("url", "reroute_audio", "shutdown");
    }

    [Fact]
    public async Task First_install_creates_the_nested_scene_one_source_per_picked_overlay_and_adds_it_to_the_scene()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts", "audio"],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        obs.Requests.Select(Type)
            .Should()
            .Equal(
                "GetSceneList",
                "GetVideoSettings",
                "CreateScene",
                "GetInputList",
                "CreateInput",
                "GetSceneItemList",
                "SetSceneItemTransform",
                "GetInputList",
                "CreateInput",
                "GetSceneItemList",
                "SetSceneItemTransform",
                "GetSceneItemList",
                "CreateSceneItem",
                "GetSourceActive"
            );
        obs.Requests[2]
            .RequestData.Should()
            .BeEquivalentTo(new Dictionary<string, object?> { ["sceneName"] = Nested });

        ObsRequest alerts = obs.Requests[4];
        alerts.RequestData!["sceneName"].Should().Be(Nested);
        alerts.RequestData["inputName"].Should().Be("NomNomzBot - Alerts");
        alerts.RequestData["inputKind"].Should().Be("browser_source");
        alerts
            .RequestData["inputSettings"]
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["url"] = $"{Origin}/overlay?widgetId={AlertsId}&token=SECRET-alerts",
                    ["width"] = 1920,
                    ["height"] = 1080,
                    ["reroute_audio"] = false,
                    ["shutdown"] = false,
                }
            );

        ObsRequest audio = obs.Requests[8];
        audio.RequestData!["inputName"].Should().Be("NomNomzBot - Bot Audio");
        audio
            .RequestData["inputSettings"]
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["url"] = $"{Origin}/overlay?widgetId={AudioId}&token=SECRET-audio",
                    ["width"] = 1,
                    ["height"] = 1,
                    ["reroute_audio"] = true,
                    ["shutdown"] = false,
                }
            );

        obs.Requests[12]
            .RequestData.Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["sceneName"] = "Main",
                    ["sourceName"] = Nested,
                    ["sceneItemEnabled"] = true,
                }
            );

        result.Value.AddedToScene.Should().BeTrue();
        result
            .Value.Overlays.Select(o => (o.Key, o.SourceName, o.Outcome, o.Error))
            .Should()
            .Equal(
                ("alerts", "NomNomzBot - Alerts", ObsOverlayInstallOutcome.Created, null),
                ("audio", "NomNomzBot - Bot Audio", ObsOverlayInstallOutcome.Created, null)
            );
        JsonSerializer
            .Serialize(result.Value)
            .Should()
            .NotContain("SECRET")
            .And.NotContain("token");
    }

    // Stoney, 2026-12-10: "the whole overlay is pixelated". A 1920-sized page on a 2560x1440 canvas was
    // stretched by OBS. The source is made at the canvas size instead, and shown at scale 1 with no bounds.
    [Fact]
    public async Task On_a_1440p_canvas_the_source_is_made_at_the_canvas_size_and_shown_unscaled()
    {
        FakeObs fake = new() { Canvas = (2560, 1440) };
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        obs.Inputs["NomNomzBot - Alerts"]["width"].Should().Be(2560);
        obs.Inputs["NomNomzBot - Alerts"]["height"].Should().Be(1440);
        obs.Inputs["NomNomzBot - Alerts"]["url"]
            .Should()
            .Be($"{Origin}/overlay?widgetId={AlertsId}&token=SECRET-alerts&canvasHeight=1440");

        ObsRequest transform = obs.Requests.Single(r => r.RequestType == "SetSceneItemTransform");
        transform.RequestData!["sceneName"].Should().Be(Nested);
        transform.RequestData["sceneItemId"].Should().Be(1);
        transform
            .RequestData["sceneItemTransform"]
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["scaleX"] = 1.0,
                    ["scaleY"] = 1.0,
                    ["boundsType"] = "OBS_BOUNDS_NONE",
                }
            );
    }

    [Fact]
    public async Task On_a_1440p_canvas_a_sized_widget_is_made_at_its_size_times_the_canvas_height_over_1080()
    {
        FakeObs fake = new() { Canvas = (2560, 1440) };
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        await service.PlaceAsync(
            Channel,
            [new ObsOverlayPlacement(ChatBoxId.ToString(), "Main", null)],
            Origin
        );

        obs.Inputs["Chat Box"]["width"].Should().Be(533);
        obs.Inputs["Chat Box"]["height"].Should().Be(800);
        ((string)obs.Inputs["Chat Box"]["url"]!).Should().EndWith("&canvasHeight=1440");
    }

    [Fact]
    public async Task Second_install_updates_the_sources_and_creates_nothing_twice()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();
        await service.InstallAsync(Channel, "Main", ["alerts"], Origin);
        obs.Requests.Clear();

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        obs.Requests.Select(Type)
            .Should()
            .Equal(
                "GetSceneList",
                "GetVideoSettings",
                "GetInputList",
                "GetInputSettings",
                "SetInputSettings",
                "GetSceneItemList",
                "GetSourceActive"
            );
        obs.Requests[4].RequestData!["inputName"].Should().Be("NomNomzBot - Alerts");
        obs.Requests[4]
            .RequestData!["inputSettings"]
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["url"] = $"{Origin}/overlay?widgetId={AlertsId}&token=SECRET-alerts",
                    ["width"] = 1920,
                    ["height"] = 1080,
                    ["reroute_audio"] = false,
                    ["shutdown"] = false,
                }
            );
        result.Value.AddedToScene.Should().BeFalse();
        result.Value.Overlays.Single().Outcome.Should().Be(ObsOverlayInstallOutcome.Updated);
        obs.Inputs.Keys.Should().Equal("NomNomzBot - Alerts");
    }

    [Fact]
    public async Task Install_into_a_live_scene_reports_on_stream_and_no_warning()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        result.Value.StreamState.Should().Be(ObsSourceStreamState.OnStream);
        result.Value.Warning.Should().BeNull();
        obs.Requests.Last().RequestData!["sourceName"].Should().Be(Nested);
    }

    [Fact]
    public async Task Install_in_studio_mode_preview_warns_the_transition_is_needed_and_never_runs_it()
    {
        FakeObs fake = new()
        {
            SourceActive = false,
            SourceShowing = true,
            StudioMode = true,
        };
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.StreamState.Should().Be(ObsSourceStreamState.PreviewOnly);
        result
            .Value.Warning.Should()
            .Be("Added, but not on stream yet. Run the Studio Mode transition.");
        obs.Requests.Select(Type).Should().NotContain("TriggerStudioModeTransition");
    }

    [Fact]
    public async Task Place_into_a_scene_that_is_not_live_gets_the_scene_not_live_wording()
    {
        FakeObs fake = new() { SourceActive = false, SourceShowing = false };
        (ObsOverlayInstallService service, FakeObs _) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Main", null)],
            Origin
        );

        result.Value.StreamState.Should().Be(ObsSourceStreamState.SceneNotLive);
        result.Value.Warning.Should().Contain("scene is not live");
        result.Value.Warning.Should().NotContain("transition");
    }

    [Fact]
    public async Task Place_checks_the_placed_source_and_stays_quiet_when_it_is_on_stream()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Main", "My alerts")],
            Origin
        );

        result.Value.Warning.Should().BeNull();
        obs.Requests.Last().RequestType.Should().Be("GetSourceActive");
        obs.Requests.Last().RequestData!["sourceName"].Should().Be("My alerts");
    }

    [Fact]
    public async Task Only_the_picked_overlays_are_installed()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        await service.InstallAsync(Channel, "Main", ["audio"], Origin);

        obs.Inputs.Keys.Should().Equal("NomNomzBot - Bot Audio");
    }

    [Fact]
    public async Task One_overlay_OBS_refuses_is_reported_failed_and_the_others_still_install()
    {
        FakeObs failing = new() { FailInputNamed = "NomNomzBot - Alerts" };
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: failing);

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts", "audio"],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Overlays[0].Outcome.Should().Be(ObsOverlayInstallOutcome.Failed);
        result.Value.Overlays[0].Error.Should().Be("Input could not be created");
        result.Value.Overlays[1].Outcome.Should().Be(ObsOverlayInstallOutcome.Created);
        obs.Inputs.Keys.Should().Equal("NomNomzBot - Bot Audio");
    }

    [Fact]
    public async Task An_unknown_overlay_key_fails_only_that_overlay()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["nonsense"],
            Origin
        );

        result.Value.Overlays.Single().Outcome.Should().Be(ObsOverlayInstallOutcome.Failed);
        obs.Inputs.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_target_scene_fails_before_anything_is_created()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Nope",
            ["alerts"],
            Origin
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        obs.Requests.Select(Type).Should().Equal("GetSceneList");
    }

    [Fact]
    public async Task No_connection_gives_the_transport_failure_code()
    {
        (ObsOverlayInstallService service, FakeObs _) = Build(connected: false);

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("OBS_NOT_CONNECTED");
    }

    [Fact]
    public async Task Placements_put_each_source_in_its_own_scene_with_the_chosen_name_and_make_no_scene()
    {
        FakeObs fake = new();
        fake.Scenes.Add("Starting");
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Main", "My alerts"), new("audio", "Starting", null)],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        obs.Requests.Select(Type).Should().NotContain("CreateScene");
        obs.Scenes.Should().Equal("Main", "Starting");
        obs.Items["Main"].Should().Equal("My alerts");
        obs.Items["Starting"].Should().Equal("Bot Audio");
        result.Value.NestedSceneName.Should().BeNull();
        result.Value.AddedToScene.Should().BeFalse();
        result
            .Value.Overlays.Select(o => (o.Key, o.SourceName, o.Outcome))
            .Should()
            .Equal(
                ("alerts", "My alerts", ObsOverlayInstallOutcome.Created),
                ("audio", "Bot Audio", ObsOverlayInstallOutcome.Created)
            );
    }

    [Fact]
    public async Task A_placement_keyed_by_a_widget_id_adds_that_widget_at_its_own_size_under_its_own_name()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new(ChatBoxId.ToString(), "Main", null)],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        obs.Items["Main"].Should().Equal("Chat Box");
        Dictionary<string, object?> settings = obs.Inputs["Chat Box"];
        settings["width"].Should().Be(400);
        settings["height"].Should().Be(600);
        result
            .Value.Overlays.Select(o => (o.Key, o.SourceName, o.Outcome))
            .Should()
            .Equal((ChatBoxId.ToString(), "Chat Box", ObsOverlayInstallOutcome.Created));
    }

    // The dashboard holds widget ids in the ULID form the JSON API sends (2026-11-25: every Add to scene failed).
    [Fact]
    public async Task A_placement_keyed_by_the_ulid_form_of_a_widget_id_adds_that_widget_and_echoes_the_key()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();
        string wireId = OwnedIdCodec.Encode(ChatBoxId);

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new(wireId, "Main", null)],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        obs.Items["Main"].Should().Equal("Chat Box");
        obs.Inputs["Chat Box"]["width"].Should().Be(400);
        result
            .Value.Overlays.Select(o => (o.Key, o.SourceName, o.Outcome))
            .Should()
            .Equal((wireId, "Chat Box", ObsOverlayInstallOutcome.Created));
    }

    [Fact]
    public async Task A_placed_source_that_already_exists_is_updated_and_added_to_the_chosen_scene_once()
    {
        FakeObs fake = new();
        fake.Scenes.Add("Starting");
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);
        await service.PlaceAsync(Channel, [new("alerts", "Main", "Alerts")], Origin);

        await service.PlaceAsync(Channel, [new("alerts", "Starting", "Alerts")], Origin);
        Result<ObsOverlayInstallResult> again = await service.PlaceAsync(
            Channel,
            [new("alerts", "Starting", "Alerts")],
            Origin
        );

        obs.Inputs.Keys.Should().Equal("Alerts");
        obs.Items["Main"].Should().Equal("Alerts");
        obs.Items["Starting"].Should().Equal("Alerts");
        again.Value.Overlays.Single().Outcome.Should().Be(ObsOverlayInstallOutcome.Updated);
    }

    private static readonly string[] WriteTypes =
    [
        "CreateInput",
        "SetInputSettings",
        "CreateSceneItem",
        "SetSceneItemTransform",
    ];

    [Fact]
    public async Task A_placement_named_after_a_camera_is_refused_by_name_and_the_camera_receives_no_write()
    {
        FakeObs fake = new();
        fake.Inputs["Webcam"] = new() { ["device_id"] = "cam-1" };
        fake.Kinds["Webcam"] = "dshow_input";
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Main", "Webcam"), new("audio", "Main", null)],
            Origin
        );

        ObsOverlayInstallEntry refused = result.Value.Overlays[0];
        refused.Outcome.Should().Be(ObsOverlayInstallOutcome.Failed);
        refused.Error.Should().Contain("\"Webcam\"").And.Contain("browser");
        obs.Inputs["Webcam"]
            .Should()
            .BeEquivalentTo(new Dictionary<string, object?> { ["device_id"] = "cam-1" });
        obs.Requests.Where(r => WriteTypes.Contains(r.RequestType))
            .Select(r =>
                r.RequestData!.GetValueOrDefault("inputName") as string
                ?? r.RequestData!.GetValueOrDefault("sourceName") as string
            )
            .Should()
            .NotContain("Webcam");
        result.Value.Overlays[1].Outcome.Should().Be(ObsOverlayInstallOutcome.Created);
    }

    [Fact]
    public async Task A_placement_named_after_a_browser_source_that_shows_another_page_is_refused_and_left_alone()
    {
        FakeObs fake = new();
        fake.Inputs["Chat"] = new() { ["url"] = "https://chat.example.com/overlay/chat" };
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Main", "Chat")],
            Origin
        );

        result.Value.Overlays.Single().Outcome.Should().Be(ObsOverlayInstallOutcome.Failed);
        result.Value.Overlays.Single().Error.Should().Contain("\"Chat\"");
        obs.Inputs["Chat"]["url"].Should().Be("https://chat.example.com/overlay/chat");
        obs.Requests.Select(Type).Should().NotContain(WriteTypes);
    }

    [Fact]
    public async Task The_install_route_refuses_a_prefixed_name_that_a_camera_already_holds()
    {
        FakeObs fake = new();
        fake.Inputs["NomNomzBot - Alerts"] = new() { ["device_id"] = "cam-1" };
        fake.Kinds["NomNomzBot - Alerts"] = "dshow_input";
        (ObsOverlayInstallService service, FakeObs obs) = Build(obs: fake);

        Result<ObsOverlayInstallResult> result = await service.InstallAsync(
            Channel,
            "Main",
            ["alerts"],
            Origin
        );

        result.Value.Overlays.Single().Outcome.Should().Be(ObsOverlayInstallOutcome.Failed);
        result.Value.Overlays.Single().Error.Should().Contain("\"NomNomzBot - Alerts\"");
        obs.Inputs["NomNomzBot - Alerts"].Keys.Should().Equal("device_id");
        obs.Requests.Select(Type).Should().NotContain(["CreateInput", "SetInputSettings"]);
    }

    [Fact]
    public async Task A_placement_into_a_scene_OBS_does_not_have_fails_only_that_overlay()
    {
        (ObsOverlayInstallService service, FakeObs obs) = Build();

        Result<ObsOverlayInstallResult> result = await service.PlaceAsync(
            Channel,
            [new("alerts", "Gone", null), new("audio", "Main", null)],
            Origin
        );

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Overlays.Select(o => (o.Key, o.Outcome))
            .Should()
            .Equal(
                ("alerts", ObsOverlayInstallOutcome.Failed),
                ("audio", ObsOverlayInstallOutcome.Created)
            );
        obs.Items["Main"].Should().Equal("Bot Audio");
        obs.Inputs.Keys.Should().Equal("Bot Audio");
    }
}
