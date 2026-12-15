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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs.PipelineActions;

/// <summary>
/// Proves "show this scene as a layer in the current scene": the nested scene's own scene item is switched on in
/// the scene the stream (or the Studio Mode preview) is showing, and OBS never gets a scene switch. Runs the real
/// action and the real control service; only the OBS transport is faked.
/// </summary>
public sealed class ObsShowNestedSceneActionTests
{
    private static readonly Guid Channel = Guid.Parse("019f2b00-5555-7000-8000-000000000001");

    private const string Scenes =
        """[{"sceneName":"Ending","sceneIndex":0},{"sceneName":"Control","sceneIndex":1},{"sceneName":"Next","sceneIndex":2}]""";

    // Control holds the nested Ending layer; Next holds none.
    private const string ControlItems =
        """[{"sceneItemId":7,"sourceName":"Webcam","sceneItemEnabled":true},{"sceneItemId":9,"sourceName":"Ending","sceneItemEnabled":false}]""";
    private const string NextItems =
        """[{"sceneItemId":4,"sourceName":"Ending","sceneItemEnabled":false}]""";
    private const string NoNestedItems =
        """[{"sceneItemId":7,"sourceName":"Webcam","sceneItemEnabled":true}]""";

    private sealed record Setup(
        string ProgramScene = "Control",
        string ControlSceneItems = ControlItems,
        bool StudioMode = false,
        string PreviewScene = "Next",
        string GroupSceneItems = OverlaysGroupItems
    );

    // Control holds two layers of Ending (ids 9 and 12).
    private const string TwiceItems =
        """[{"sceneItemId":7,"sourceName":"Webcam","sceneItemEnabled":true},{"sceneItemId":9,"sourceName":"Ending","sceneItemEnabled":false},{"sceneItemId":12,"sourceName":"Ending","sceneItemEnabled":false}]""";

    // Control holds the group Overlays; Ending sits inside that group (item id 31).
    private const string GroupedItems =
        """[{"sceneItemId":7,"sourceName":"Webcam","sceneItemEnabled":true},{"sceneItemId":20,"sourceName":"Overlays","isGroup":true,"sceneItemEnabled":true}]""";
    private const string OverlaysGroupItems =
        """[{"sceneItemId":31,"sourceName":"Ending","sceneItemEnabled":false}]""";

    private static IEnumerable<string> Writes(List<ObsRequest> sent) =>
        sent.Where(r => r.RequestType == "SetSceneItemEnabled")
            .Select(r =>
                $"{r.RequestData!["sceneName"]}#{r.RequestData["sceneItemId"]}={r.RequestData["sceneItemEnabled"]}"
            );

    private static (ObsControlService Control, List<ObsRequest> Sent) Build(Setup setup)
    {
        List<ObsRequest> sent = [];
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(
            sent,
            request => Answer(setup, request)
        );
        return (new ObsControlService(transport), sent);
    }

    private static ObsResponse Answer(Setup setup, ObsRequest request)
    {
        string? scene = request.RequestData?.GetValueOrDefault("sceneName") as string;
        Dictionary<string, object?> data = request.RequestType switch
        {
            "GetSceneList" => new()
            {
                ["currentProgramSceneName"] = setup.ProgramScene,
                ["scenes"] = Scenes,
            },
            "GetSceneItemList" => new()
            {
                ["sceneItems"] = scene == "Control" ? setup.ControlSceneItems : NextItems,
            },
            "GetGroupSceneItemList" => new() { ["sceneItems"] = setup.GroupSceneItems },
            "GetStudioModeEnabled" => new() { ["studioModeEnabled"] = setup.StudioMode },
            "GetCurrentPreviewScene" => new() { ["currentPreviewSceneName"] = setup.PreviewScene },
            "GetSceneItemId" => new() { ["sceneItemId"] = scene == "Control" ? 9 : 4 },
            _ => [],
        };
        return new ObsResponse(true, data, null);
    }

    private static PipelineExecutionContext Context() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "u1",
            TriggeredByDisplayName = "kittE",
            MessageId = "m1",
            RawMessage = "!ending",
        };

    private static ActionDefinition Definition(string json) =>
        new()
        {
            Type = "obs_show_nested_scene",
            Parameters = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json),
        };

    private static ObsRequest TheWrite(List<ObsRequest> sent) =>
        sent.Single(r => r.RequestType == "SetSceneItemEnabled");

    [Fact]
    public async Task Shows_the_nested_scene_layer_in_the_program_scene_and_switches_no_scene()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending"}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ObsRequest write = TheWrite(sent);
        write
            .RequestData.Should()
            .BeEquivalentTo(
                new Dictionary<string, object?>
                {
                    ["sceneName"] = "Control",
                    ["sceneItemId"] = 9,
                    ["sceneItemEnabled"] = true,
                }
            );
        sent.Select(r => r.RequestType)
            .Should()
            .NotContain([
                "SetCurrentProgramScene",
                "SetCurrentPreviewScene",
                "TriggerStudioModeTransition",
            ]);
    }

    [Fact]
    public async Task Hides_the_layer_when_visible_is_false()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","visible":false}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        TheWrite(sent).RequestData!["sceneItemEnabled"].Should().Be(false);
    }

    [Fact]
    public async Task A_scene_that_is_not_a_layer_of_the_current_scene_fails_clearly_and_changes_nothing()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(
            new Setup(ControlSceneItems: NoNestedItems)
        );
        PipelineExecutionContext ctx = Context();

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            ctx,
            Definition("""{"scene":"Ending"}""")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Ending").And.Contain("Control");
        ctx.Variables["obs.last_error"].Should().Be(result.ErrorMessage);
        sent.Select(r => r.RequestType).Should().NotContain(r => r.StartsWith("Set"));
    }

    [Fact]
    public async Task A_scene_OBS_does_not_have_fails_and_changes_nothing()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Webcam"}""")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Webcam");
        sent.Select(r => r.RequestType).Should().NotContain(r => r.StartsWith("Set"));
    }

    [Fact]
    public async Task Studio_mode_with_the_preview_choice_changes_the_preview_scene_only()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup(StudioMode: true));

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","target":"preview"}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ObsRequest write = TheWrite(sent);
        write.RequestData!["sceneName"].Should().Be("Next");
        write.RequestData["sceneItemId"].Should().Be(4);
        sent.Select(r => r.RequestType)
            .Should()
            .NotContain([
                "SetCurrentProgramScene",
                "SetCurrentPreviewScene",
                "TriggerStudioModeTransition",
            ]);
    }

    [Fact]
    public async Task Studio_mode_with_the_program_choice_changes_the_program_scene_not_the_preview()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup(StudioMode: true));

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","target":"program"}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        TheWrite(sent).RequestData!["sceneName"].Should().Be("Control");
    }

    [Fact]
    public async Task The_preview_choice_without_studio_mode_fails_and_does_not_fall_back_to_program()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup(StudioMode: false));

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","target":"preview"}""")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Studio Mode");
        sent.Select(r => r.RequestType).Should().NotContain(r => r.StartsWith("Set"));
    }

    [Fact]
    public async Task A_missing_scene_fails_and_sends_nothing()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("{}")
        );

        result.Succeeded.Should().BeFalse();
        sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_scene_that_is_a_layer_twice_flips_both_items_by_id()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(
            new Setup(ControlSceneItems: TwiceItems)
        );

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending"}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        Writes(sent).Should().Equal("Control#9=True", "Control#12=True");
        sent.Select(r => r.RequestType).Should().NotContain("GetSceneItemId");
    }

    [Fact]
    public async Task A_scene_inside_a_group_of_the_host_scene_is_flipped_in_its_group()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(
            new Setup(ControlSceneItems: GroupedItems)
        );

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","visible":false}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        Writes(sent).Should().Equal("Overlays#31=False");
    }

    [Theory]
    [InlineData("""{"scene":"Ending","visible":"flase"}""")]
    [InlineData("""{"scene":"Ending","visible":"{missing}"}""")]
    [InlineData("""{"scene":"Ending","visible":""}""")]
    public async Task A_visible_value_that_is_not_clearly_true_or_false_fails_before_any_write(
        string json
    )
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());
        PipelineExecutionContext ctx = Context();

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            ctx,
            Definition(json)
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("visible").And.Contain("true or false");
        ctx.Variables["obs.last_error"].Should().Be(result.ErrorMessage);
        sent.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"scene":"Ending","target":"sideways"}""")]
    [InlineData("""{"scene":"Ending","visible":"flase"}""")]
    public async Task An_invalid_param_value_fails_with_the_invalid_param_code(string json)
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition(json)
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("INVALID_PARAM");
        sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_scene_and_a_scene_that_is_not_a_layer_keep_the_not_found_code()
    {
        (ObsControlService control, _) = Build(new Setup());
        ActionResult missing = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Nowhere"}""")
        );
        (ObsControlService noLayer, _) = Build(new Setup(ControlSceneItems: NoNestedItems));
        ActionResult notLayer = await new ObsShowNestedSceneAction(noLayer).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending"}""")
        );

        missing.ErrorCode.Should().Be("NOT_FOUND");
        notLayer.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_visible_variable_is_resolved_like_the_other_params()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());
        PipelineExecutionContext ctx = Context();
        ctx.Variables["flag"] = "false";

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            ctx,
            Definition("""{"scene":"Ending","visible":"{flag}"}""")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        Writes(sent).Should().Equal("Control#9=False");
    }

    [Fact]
    public async Task The_set_source_action_also_fails_on_an_unclear_visible_value_and_sends_nothing()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsSetSourceAction(control).ExecuteAsync(
            Context(),
            new ActionDefinition
            {
                Type = "obs_set_source",
                Parameters = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                    """{"scene":"Control","source":"Ending","visible":"flase"}"""
                ),
            }
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("visible");
        sent.Should().BeEmpty();
    }

    [Fact]
    public async Task The_preview_choice_refuses_when_the_preview_is_the_scene_on_air_and_changes_nothing()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(
            new Setup(StudioMode: true, PreviewScene: "Control")
        );

        ActionResult result = await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending","target":"preview"}""")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Control").And.Contain("on air");
        sent.Select(r => r.RequestType).Should().NotContain(r => r.StartsWith("Set"));
    }

    [Fact]
    public async Task The_write_uses_the_item_ids_read_so_no_name_is_looked_up_again()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        await new ObsShowNestedSceneAction(control).ExecuteAsync(
            Context(),
            Definition("""{"scene":"Ending"}""")
        );

        sent.Select(r => r.RequestType).Should().NotContain("GetSceneItemId");
        Writes(sent).Should().Equal("Control#9=True");
    }

    [Fact]
    public void The_scene_is_picked_from_the_nested_scenes_and_the_target_is_a_closed_choice()
    {
        ObsShowNestedSceneAction action = new(Substitute.For<IObsControlService>());

        PipelineActionFieldDescriptor scene = action.Fields.Single(f => f.Name == "scene");
        PipelineActionFieldDescriptor target = action.Fields.Single(f => f.Name == "target");

        scene.Kind.Should().Be(PipelineActionFieldKind.ObsNestedScene);
        scene.Required.Should().BeTrue();
        target.Kind.Should().Be(PipelineActionFieldKind.Enum);
        target.Options.Should().Equal("program", "preview");
    }

    [Fact]
    public async Task The_existing_show_or_hide_source_action_still_sends_the_same_requests()
    {
        (ObsControlService control, List<ObsRequest> sent) = Build(new Setup());

        ActionResult result = await new ObsSetSourceAction(control).ExecuteAsync(
            Context(),
            new ActionDefinition
            {
                Type = "obs_set_source",
                Parameters = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                    """{"scene":"Control","source":"Ending","visible":true}"""
                ),
            }
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        sent.Select(r => r.RequestType).Should().Equal("GetSceneItemId", "SetSceneItemEnabled");
        TheWrite(sent).RequestData!["sceneItemId"].Should().Be(9);
    }
}
