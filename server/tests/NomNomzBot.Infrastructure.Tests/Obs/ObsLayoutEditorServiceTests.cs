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
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.LayoutEditor;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the visual editor's OBS surface against a fake OBS shaped like kittE's setup: a "Control" scene that nests
/// "Unity" and "Ending", one webcam shared by "Main" and "Unity", and Studio Mode. The real control, install and
/// editor services run; only the transport is faked, so every case asserts the requests OBS received, the outcome
/// per edit and the scenes each edit reaches.
/// </summary>
public sealed class ObsLayoutEditorServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000fe01");
    private static readonly Guid OwnWidget = Guid.Parse("0192a000-0000-7000-8000-00000000fe02");
    private static readonly Guid ForeignWidget = Guid.Parse("0192a000-0000-7000-8000-00000000fe03");
    private const string Origin = "https://bot.example.test";
    private const string WidgetToken = "SECRET-editor-token";

    private static string Item(int id, string source, string? kind) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object?>
            {
                ["sceneItemId"] = id,
                ["sourceName"] = source,
                ["inputKind"] = kind,
                ["isGroup"] = null,
                ["sceneItemEnabled"] = true,
                ["sceneItemLocked"] = false,
            }
        );

    private static string Items(params string[] items) => "[" + string.Join(",", items) + "]";

    // A nested scene is an item whose source is the scene; OBS reports no input kind for it.
    private static Dictionary<string, string> KittesScenes() =>
        new()
        {
            ["Control"] = Items(Item(1, "Unity", null), Item(2, "Ending", null)),
            ["Unity"] = Items(
                Item(1, "Webcam", "dshow_input"),
                Item(2, "Title", "text_gdiplus_v3")
            ),
            ["Ending"] = ObsSceneLayoutFixtures.EndingItems,
            ["Main"] = ObsSceneLayoutFixtures.MainItems,
            ["Loop A"] = Items(Item(1, "Loop B", null)),
            ["Loop B"] = Items(Item(1, "Loop A", null)),
        };

    private sealed class FakeObs(Dictionary<string, string> scenes)
    {
        public List<ObsRequest> Requests { get; } = [];
        public string Program { get; set; } = "Control";
        public bool StudioMode { get; set; }
        public string Preview { get; set; } = "Main";
        public Func<ObsRequest, bool> Refuse { get; set; } = _ => false;

        /// <summary>The inputs OBS lists by name and kind; the fixture answers each one's settings.</summary>
        public string Inputs { get; set; } = "[]";

        public ObsResponse Answer(ObsRequest request)
        {
            if (Refuse(request))
                return new(false, null, $"{request.RequestType} refused");

            return request.RequestType switch
            {
                "GetSceneList" => Ok(
                    ("currentProgramSceneName", Program),
                    (
                        "scenes",
                        JsonSerializer.Serialize(
                            scenes.Keys.Select(name => new { sceneName = name })
                        )
                    )
                ),
                "GetSceneItemList" => Ok(
                    ("sceneItems", scenes.GetValueOrDefault(SceneOf(request)) ?? "[]")
                ),
                "GetStudioModeEnabled" => Ok(("studioModeEnabled", StudioMode)),
                "GetCurrentPreviewScene" => StudioMode switch
                {
                    true => Ok(("currentPreviewSceneName", Preview)),
                    false => new(false, null, "Studio mode is not active."),
                },
                "GetInputList" => Ok(("inputs", Inputs)),
                "GetSourceActive" => Ok(("videoActive", true), ("videoShowing", true)),
                "SetSceneItemTransform"
                or "SetSceneItemEnabled"
                or "SetSceneItemLocked"
                or "SetSceneItemIndex"
                or "RemoveSceneItem"
                or "SetSourceFilterEnabled"
                or "SetInputSettings"
                or "CreateInput" => Ok(),
                _ => ObsSceneLayoutFixtures.Answer(request),
            };
        }

        private static string SceneOf(ObsRequest request) =>
            request.RequestData?["sceneName"] as string ?? "";

        private static ObsResponse Ok(params (string Key, object? Value)[] fields) =>
            new(true, fields.ToDictionary(f => f.Key, f => f.Value), null);
    }

    // Every obs-websocket read starts with "Get"; anything else changes OBS.
    private static List<ObsRequest> Writes(FakeObs obs) =>
        [.. obs.Requests.Where(r => !r.RequestType.StartsWith("Get", StringComparison.Ordinal))];

    private static (ObsLayoutEditorService Service, FakeObs Obs, IObsTransport Transport) Build(
        bool flagOn = true,
        Dictionary<string, string>? scenes = null
    )
    {
        FakeObs obs = new(scenes ?? KittesScenes());
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(obs.Requests, obs.Answer);
        ObsControlService control = new(transport);

        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetAsync(Channel.ToString(), OwnWidget.ToString(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success(Widget())));
        widgets
            .GetAsync(Channel.ToString(), ForeignWidget.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(Errors.NotFound<WidgetDetail>("Widget", ForeignWidget.ToString()))
            );

        IFeatureFlagService flags = Substitute.For<IFeatureFlagService>();
        flags
            .IsEnabledForAsync(
                ClientVisibleFlags.VisualEditor,
                Channel,
                Arg.Any<CancellationToken>()
            )
            .Returns(flagOn);

        ObsLayoutEditorService service = new(
            control,
            new ObsOverlayInstallService(control, widgets),
            widgets,
            flags
        );
        return (service, obs, transport);
    }

    private static WidgetDetail Widget() =>
        new(
            OwnWidget,
            "Follower Goal",
            null,
            "vue",
            "",
            true,
            $"http://localhost:8080/overlay?widgetId={OwnWidget}&token={WidgetToken}",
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
            false
        );

    private static async Task<ObsLayoutEditsResult> ApplyAsync(
        ObsLayoutEditorService service,
        bool dryRun,
        params ObsLayoutEdit[] edits
    )
    {
        Result<ObsLayoutEditsResult> result = await service.ApplyEditsAsync(
            Channel,
            new(edits, dryRun),
            Origin
        );
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    private static ObsLayoutEdit Show(string scene, int itemId) =>
        new(ObsLayoutEditType.SetEnabled, scene, itemId, Enabled: true);

    private static IReadOnlyDictionary<string, JsonElement> Settings(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public async Task With_the_flag_off_both_reads_and_the_edits_answer_FEATURE_DISABLED_and_send_nothing()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build(flagOn: false);

        Result<ObsSceneLayoutDto> layout = await service.GetSceneLayoutAsync(Channel);
        Result<IReadOnlyList<ObsInputKindDto>> kinds = await service.GetInputKindsAsync(Channel);
        Result<ObsLayoutEditsResult> edits = await service.ApplyEditsAsync(
            Channel,
            new([Show("Unity", 2)]),
            Origin
        );

        layout.ErrorCode.Should().Be("FEATURE_DISABLED");
        kinds.ErrorCode.Should().Be("FEATURE_DISABLED");
        edits.ErrorCode.Should().Be("FEATURE_DISABLED");
        obs.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task With_the_flag_on_the_layout_read_is_the_obs_layout()
    {
        (ObsLayoutEditorService service, _, _) = Build();

        Result<ObsSceneLayoutDto> layout = await service.GetSceneLayoutAsync(Channel);

        layout.IsSuccess.Should().BeTrue(layout.ErrorMessage);
        layout.Value.CurrentProgramScene.Should().Be("Control");
        layout
            .Value.Scenes.Select(s => s.Name)
            .Should()
            .Equal("Control", "Unity", "Ending", "Main", "Loop A", "Loop B");
    }

    [Fact]
    public async Task A_dry_run_checks_every_edit_answers_its_reach_and_sends_no_write()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            true,
            Show("Unity", 2),
            new(
                ObsLayoutEditType.SetTransform,
                "Main",
                1,
                Transform: new(PositionX: 10, CropLeft: 4)
            ),
            new(ObsLayoutEditType.AddWidget, "Main", WidgetId: OwnWidget),
            new(
                ObsLayoutEditType.SetInputSettings,
                InputName: "Title",
                InputSettings: Settings("""{"text":"Starting soon"}""")
            )
        );

        Writes(obs).Should().BeEmpty();
        result.Layout.Should().BeNull();
        result.Results.Select(r => r.Status).Should().AllBeEquivalentTo(ObsLayoutEditStatus.Valid);
        result.Results.Select(r => r.Index).Should().Equal(0, 1, 2, 3);
        result.Results[0].ReachedScenes.Should().Equal("Unity", "Control");
        result.Results[0].ReachesProgram.Should().BeTrue();
        result.Results[1].ReachedScenes.Should().Equal("Main");
        result.Results[1].ReachesProgram.Should().BeFalse();
    }

    [Fact]
    public async Task Reach_follows_nested_scenes_upward_through_groups_and_stops_at_a_cycle()
    {
        (ObsLayoutEditorService service, _, _) = Build();

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            true,
            Show("Ending", 1),
            Show("Loop A", 1),
            Show("Overlay Group", 4),
            new(
                ObsLayoutEditType.SetFilterEnabled,
                SourceName: "Webcam",
                FilterName: "Sharpen",
                Enabled: true
            )
        );

        result.Results[0].ReachedScenes.Should().Equal("Ending", "Control");
        result.Results[1].ReachedScenes.Should().Equal("Loop A", "Loop B");
        // A group is not a scene: its item reaches the scene that holds the group.
        result.Results[2].ReachedScenes.Should().Equal("Main");
        // A filter sits on the source, so it shows in every scene that holds the shared webcam.
        result.Results[3].ReachedScenes.Should().BeEquivalentTo("Main", "Unity", "Control");
    }

    [Fact]
    public async Task Reach_stops_sixteen_scenes_up_a_nesting_chain()
    {
        Dictionary<string, string> chain = new() { ["S0"] = Items(Item(1, "Cam", "dshow_input")) };
        for (int i = 1; i <= 20; i++)
            chain[$"S{i}"] = Items(Item(1, $"S{i - 1}", null));
        (ObsLayoutEditorService service, _, _) = Build(scenes: chain);

        ObsLayoutEditsResult result = await ApplyAsync(service, true, Show("S0", 1));

        result
            .Results[0]
            .ReachedScenes.Should()
            .Equal(Enumerable.Range(0, 17).Select(i => $"S{i}"));
    }

    [Fact]
    public async Task Without_studio_mode_no_edit_reaches_the_preview_and_the_preview_is_not_read()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Program = "Main";
        obs.StudioMode = false;

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            true,
            Show("Unity", 2),
            Show("Main", 1)
        );

        result.Results.Select(r => r.ReachesPreview).Should().Equal(false, false);
        result.Results.Select(r => r.ReachesProgram).Should().Equal(false, true);
        obs.Requests.Should().NotContain(r => r.RequestType == "GetCurrentPreviewScene");
    }

    [Fact]
    public async Task With_studio_mode_on_an_edit_in_the_preview_scene_reaches_the_preview_and_not_the_program()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Program = "Main";
        obs.StudioMode = true;
        obs.Preview = "Control";

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            true,
            Show("Unity", 2),
            Show("Main", 1)
        );

        result.Results[0].ReachesPreview.Should().BeTrue();
        result.Results[0].ReachesProgram.Should().BeFalse();
        result.Results[1].ReachesPreview.Should().BeFalse();
        result.Results[1].ReachesProgram.Should().BeTrue();
    }

    [Fact]
    public async Task Every_edit_kind_is_written_in_one_halting_batch_and_nothing_switches_the_program_or_preview_scene()
    {
        (ObsLayoutEditorService service, FakeObs obs, IObsTransport transport) = Build();
        obs.StudioMode = true;
        obs.Preview = "Main";

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            false,
            new(ObsLayoutEditType.SetTransform, "Unity", 1, Transform: new(PositionX: 12.5)),
            Show("Unity", 2),
            new(ObsLayoutEditType.SetLocked, "Unity", 2, Locked: true),
            new(ObsLayoutEditType.SetIndex, "Unity", 2, Index: 0),
            new(ObsLayoutEditType.RemoveItem, "Ending", 1),
            new(
                ObsLayoutEditType.SetFilterEnabled,
                SourceName: "Webcam",
                FilterName: "Sharpen",
                Enabled: true
            ),
            new(
                ObsLayoutEditType.SetInputSettings,
                InputName: "Title",
                InputSettings: Settings("""{"text":"BRB","font":{"face":"Arial","size":48}}""")
            ),
            new(ObsLayoutEditType.AddWidget, "Main", WidgetId: OwnWidget, SourceName: "Goal")
        );

        result
            .Results.Select(r => r.Status)
            .Should()
            .AllBeEquivalentTo(ObsLayoutEditStatus.Applied);
        result.Layout.Should().NotBeNull();
        obs.Requests.Select(r => r.RequestType)
            .Should()
            .NotContain(
                new[]
                {
                    "SetCurrentProgramScene",
                    "SetCurrentPreviewScene",
                    "TriggerStudioModeTransition",
                }
            );

        List<ObsRequestBatch> editBatches =
        [
            .. transport
                .ReceivedCalls()
                .Where(call => call.GetMethodInfo().Name == nameof(IObsTransport.SendBatchAsync))
                .Select(call => (ObsRequestBatch)call.GetArguments()[2]!)
                .Where(batch => batch.Requests.Any(r => !r.RequestType.StartsWith("Get"))),
        ];
        editBatches.Should().ContainSingle();
        editBatches[0].HaltOnFailure.Should().BeTrue();
        editBatches[0]
            .Requests.Select(r => r.RequestType)
            .Should()
            .Equal(
                "SetSceneItemTransform",
                "SetSceneItemEnabled",
                "SetSceneItemLocked",
                "SetSceneItemIndex",
                "RemoveSceneItem",
                "SetSourceFilterEnabled",
                "SetInputSettings"
            );

        IReadOnlyDictionary<string, object?> transform =
            (IReadOnlyDictionary<string, object?>)
                editBatches[0].Requests[0].RequestData!["sceneItemTransform"]!;
        transform.Should().BeEquivalentTo(new Dictionary<string, object?> { ["positionX"] = 12.5 });

        IReadOnlyDictionary<string, object?> settings =
            (IReadOnlyDictionary<string, object?>)
                editBatches[0].Requests[6].RequestData!["inputSettings"]!;
        settings["text"].Should().Be("BRB");
        ((IReadOnlyDictionary<string, object?>)settings["font"]!)
            .Should()
            .BeEquivalentTo(new Dictionary<string, object?> { ["face"] = "Arial", ["size"] = 48L });
        editBatches[0].Requests[6].RequestData!["overwrite"].Should().Be(false);
    }

    [Theory]
    [InlineData("Title", "url")]
    [InlineData("Title", "local_file")]
    [InlineData("Title", "image_path")]
    [InlineData("Title", "is_local_file")]
    [InlineData("Pop", "text")]
    [InlineData("Webcam", "text")]
    public async Task A_refused_input_settings_key_or_kind_fails_validation_and_nothing_is_written(
        string inputName,
        string key
    )
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();

        Result<ObsLayoutEditsResult> result = await service.ApplyEditsAsync(
            Channel,
            new([
                Show("Unity", 2),
                new(
                    ObsLayoutEditType.SetInputSettings,
                    InputName: inputName,
                    InputSettings: Settings($$"""{"{{key}}":"x"}""")
                ),
            ]),
            Origin
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("edits[1]");
        Writes(obs).Should().BeEmpty();
    }

    [Fact]
    public async Task An_edit_of_an_item_obs_does_not_have_or_too_many_edits_fail_validation_and_nothing_is_written()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();

        Result<ObsLayoutEditsResult> missing = await service.ApplyEditsAsync(
            Channel,
            new([Show("Unity", 99)]),
            Origin
        );
        Result<ObsLayoutEditsResult> tooMany = await service.ApplyEditsAsync(
            Channel,
            new([.. Enumerable.Repeat(Show("Unity", 2), ObsLayoutEditsRequest.MaxEdits + 1)]),
            Origin
        );

        missing.ErrorCode.Should().Be("VALIDATION_FAILED");
        tooMany.ErrorCode.Should().Be("VALIDATION_FAILED");
        Writes(obs).Should().BeEmpty();
    }

    [Fact]
    public async Task Adding_another_channels_widget_is_refused_and_nothing_is_written()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();

        Result<ObsLayoutEditsResult> result = await service.ApplyEditsAsync(
            Channel,
            new([new(ObsLayoutEditType.AddWidget, "Main", WidgetId: ForeignWidget)]),
            Origin
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        Writes(obs).Should().BeEmpty();
    }

    private static string InputList(params (string Name, string Kind)[] inputs) =>
        JsonSerializer.Serialize(
            inputs.Select(i => new { inputName = i.Name, inputKind = i.Kind })
        );

    [Theory]
    [InlineData("Webcam", "dshow_input", false)]
    [InlineData("Webcam", "dshow_input", true)]
    [InlineData("Chat", "browser_source", false)]
    [InlineData("Alerts", "browser_source", false)]
    public async Task A_widget_named_after_a_source_that_is_not_our_overlay_is_refused_and_nothing_is_written(
        string name,
        string kind,
        bool dryRun
    )
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Inputs = InputList((name, kind));

        Result<ObsLayoutEditsResult> result = await service.ApplyEditsAsync(
            Channel,
            new(
                [
                    Show("Unity", 2),
                    new(ObsLayoutEditType.AddWidget, "Main", WidgetId: OwnWidget, SourceName: name),
                ],
                dryRun
            ),
            Origin
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("edits[1]").And.Contain($"\"{name}\"");
        Writes(obs).Should().BeEmpty();
    }

    [Fact]
    public async Task A_widget_without_a_chosen_name_is_checked_under_its_own_name()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Inputs = InputList(("Follower Goal", "dshow_input"));

        Result<ObsLayoutEditsResult> result = await service.ApplyEditsAsync(
            Channel,
            new([new(ObsLayoutEditType.AddWidget, "Main", WidgetId: OwnWidget)]),
            Origin
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("\"Follower Goal\"");
        Writes(obs).Should().BeEmpty();
    }

    [Fact]
    public async Task A_source_that_already_shows_a_bot_overlay_is_updated_in_place()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Inputs = InputList(("Pop", "browser_source"));

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            false,
            new ObsLayoutEdit(
                ObsLayoutEditType.AddWidget,
                "Main",
                WidgetId: OwnWidget,
                SourceName: "Pop"
            )
        );

        result.Results.Single().Status.Should().Be(ObsLayoutEditStatus.Applied);
        ObsRequest written = Writes(obs).First();
        written.RequestType.Should().Be("SetInputSettings");
        written.RequestData!["inputName"].Should().Be("Pop");
        obs.Requests.Select(r => r.RequestType).Should().NotContain("CreateInput");
    }

    [Fact]
    public async Task An_added_widget_reaches_obs_with_its_token_and_the_result_never_carries_it()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            false,
            new ObsLayoutEdit(
                ObsLayoutEditType.AddWidget,
                "Main",
                WidgetId: OwnWidget,
                SourceName: "Goal"
            )
        );

        ObsRequest created = obs.Requests.Single(r => r.RequestType == "CreateInput");
        created.RequestData!["sceneName"].Should().Be("Main");
        created.RequestData["inputName"].Should().Be("Goal");
        string url = (string)
            ((IReadOnlyDictionary<string, object?>)created.RequestData["inputSettings"]!)["url"]!;
        url.Should().StartWith(Origin).And.Contain(WidgetToken);

        result.Results.Single().Status.Should().Be(ObsLayoutEditStatus.Applied);
        JsonSerializer
            .Serialize(result, JsonSerializerOptions.Web)
            .Should()
            .NotContain(WidgetToken);
    }

    [Fact]
    public async Task The_first_failing_edit_stops_the_run_and_every_later_edit_is_skipped()
    {
        (ObsLayoutEditorService service, FakeObs obs, _) = Build();
        obs.Refuse = request => request.RequestType == "SetSceneItemLocked";

        ObsLayoutEditsResult result = await ApplyAsync(
            service,
            false,
            Show("Unity", 2),
            new(ObsLayoutEditType.SetLocked, "Unity", 2, Locked: true),
            new(ObsLayoutEditType.SetIndex, "Unity", 2, Index: 0),
            new(ObsLayoutEditType.AddWidget, "Main", WidgetId: OwnWidget)
        );

        result
            .Results.Select(r => r.Status)
            .Should()
            .Equal(
                ObsLayoutEditStatus.Applied,
                ObsLayoutEditStatus.Failed,
                ObsLayoutEditStatus.Skipped,
                ObsLayoutEditStatus.Skipped
            );
        result.Results[1].Error.Should().Contain("SetSceneItemLocked refused");
        result.Results[2].Error.Should().BeNull();
        obs.Requests.Select(r => r.RequestType)
            .Should()
            .NotContain(new[] { "SetSceneItemIndex", "CreateInput" });
    }
}
