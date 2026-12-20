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

using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the scene-layout read: it keeps OBS's scene order and item order, carries every transform field as OBS
/// reports it (bounds, crop, rotation), flags hidden items, and fills a group with its children from
/// <c>GetGroupSceneItemList</c>. It only ever reads from OBS.
/// </summary>
public sealed class ObsSceneLayoutTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f9a1");

    private static (ObsControlService Service, List<ObsRequest> Requests) Build(
        Func<ObsRequest, ObsResponse>? answer = null
    )
    {
        List<ObsRequest> requests = [];
        return (new(ObsSceneLayoutFixtures.Transport(requests, answer)), requests);
    }

    // The fixture, except that every request of one type for one name is refused.
    private static Func<ObsRequest, ObsResponse> Refusing(string requestType, string name) =>
        request =>
            (
                request.RequestType == requestType
                && request.RequestData?.Values.Contains(name) == true
            ) switch
            {
                true => new(false, null, $"{requestType} refused for {name}"),
                false => ObsSceneLayoutFixtures.Answer(request),
            };

    private static async Task<ObsSceneLayoutDto> ReadLayoutAsync(
        Func<ObsRequest, ObsResponse>? answer = null
    )
    {
        (ObsControlService service, _) = Build(answer);
        Result<ObsSceneLayoutDto> result = await service.GetSceneLayoutAsync(Channel);
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    [Fact]
    public async Task Reads_the_canvas_the_live_scene_and_the_scenes_in_obs_order()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        layout.Canvas.Should().Be(new ObsCanvasSizeDto(1920, 1080));
        layout.CurrentProgramScene.Should().Be("Main");
        layout.Scenes.Select(s => s.Name).Should().Equal("Ending", "Main");
        layout
            .Scenes[1]
            .Items.Select(i => i.SourceName)
            .Should()
            .Equal("Webcam", "Pop", "Overlay Group");
    }

    [Fact]
    public async Task Names_the_loaded_scene_collection_and_gives_no_reason_when_there_is_a_layout()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        layout.SceneCollection.Should().Be("Stream");
        layout.Unavailable.Should().BeNull();
    }

    [Fact]
    public async Task Says_there_is_no_scene_collection_when_obs_has_none_loaded()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync(request =>
            (request.RequestType == "GetSceneCollectionList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["currentSceneCollectionName"] = "",
                        ["sceneCollections"] = "[]",
                    },
                    null
                ),
                false => ObsSceneLayoutFixtures.Answer(request),
            }
        );

        layout.Unavailable.Should().Be(ObsLayoutUnavailableReason.NoSceneCollection);
        layout.SceneCollection.Should().BeNull();
        layout.Scenes.Should().BeEmpty();
        layout.CurrentProgramScene.Should().BeNull();
        layout.Canvas.Should().Be(new ObsCanvasSizeDto(0, 0));
    }

    [Fact]
    public async Task A_hidden_item_keeps_its_place_and_is_flagged_disabled()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        ObsLayoutItemDto logo = layout.Scenes.Single(s => s.Name == "Ending").Items.Single();
        logo.SourceName.Should().Be("Logo");
        logo.InputKind.Should().Be("image_source");
        logo.Enabled.Should().BeFalse();
        logo.Transform.PositionX.Should().Be(860);
        logo.Transform.ScaleX.Should().Be(2);
        logo.Transform.Width.Should().Be(200);
    }

    [Fact]
    public async Task A_cropped_item_carries_the_crop_and_the_drawn_size()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        ObsLayoutItemDto webcam = layout.Scenes.Single(s => s.Name == "Main").Items[0];
        webcam.Locked.Should().BeTrue();
        webcam.InputKind.Should().Be("dshow_input");
        webcam.Transform.PositionX.Should().Be(1500.5);
        (webcam.Transform.CropTop, webcam.Transform.CropBottom).Should().Be((10d, 20d));
        (webcam.Transform.CropLeft, webcam.Transform.CropRight).Should().Be((0d, 0d));
        (webcam.Transform.SourceWidth, webcam.Transform.SourceHeight).Should().Be((400d, 330d));
        (webcam.Transform.Width, webcam.Transform.Height).Should().Be((400d, 300d));
        webcam.IsGroup.Should().BeFalse();
        webcam.Children.Should().BeNull();
    }

    [Fact]
    public async Task A_bounds_item_carries_the_bounds_type_size_and_blend_mode()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        ObsLayoutItemDto pop = layout.Scenes.Single(s => s.Name == "Main").Items[1];
        pop.SourceName.Should().Be("Pop");
        pop.BlendMode.Should().Be("OBS_BLEND_ADDITIVE");
        pop.Transform.BoundsType.Should().Be("OBS_BOUNDS_SCALE_INNER");
        (pop.Transform.BoundsWidth, pop.Transform.BoundsHeight).Should().Be((640d, 360d));
        pop.Transform.BoundsAlignment.Should().Be(0);
        pop.Transform.Alignment.Should().Be(5);
    }

    [Fact]
    public async Task A_group_has_no_input_kind_and_carries_its_children_with_their_own_transform()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        ObsLayoutItemDto group = layout.Scenes.Single(s => s.Name == "Main").Items[2];
        group.IsGroup.Should().BeTrue();
        group.InputKind.Should().BeNull();
        group.Children.Should().NotBeNull();
        group.Children!.Select(c => c.SourceName).Should().Equal("Chat", "Alerts");
        ObsLayoutItemDto chat = group.Children![0];
        chat.SceneItemId.Should().Be(4);
        chat.InputKind.Should().Be("browser_source");
        (chat.Transform.ScaleX, chat.Transform.Rotation, chat.Transform.Alignment)
            .Should()
            .Be((0.5, 15.5, 9));
        group.Children![1].Enabled.Should().BeFalse();
        group.Children![0].Children.Should().BeNull();
    }

    [Fact]
    public async Task Only_reads_from_obs_and_asks_for_each_group_once()
    {
        (ObsControlService service, List<ObsRequest> requests) = Build();

        await service.GetSceneLayoutAsync(Channel);

        requests
            .Select(r => r.RequestType)
            .Should()
            .OnlyContain(t =>
                t == "GetSceneList"
                || t == "GetVideoSettings"
                || t == "GetSceneItemList"
                || t == "GetGroupSceneItemList"
                || t == "GetInputSettings"
                || t == "GetSourceFilterList"
                || t == "GetSceneCollectionList"
            );
        requests
            .Where(r => r.RequestType == "GetGroupSceneItemList")
            .Select(r => r.RequestData!["sceneName"])
            .Should()
            .Equal("Overlay Group");
        requests
            .Where(r => r.RequestType == "GetInputSettings")
            .Select(r => r.RequestData!["inputName"])
            .Should()
            .BeEquivalentTo(["Pop", "Chat", "Alerts"]);
    }

    [Fact]
    public async Task A_browser_source_on_the_bot_widget_page_names_its_widget_and_others_name_none()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        List<ObsLayoutItemDto> main = [.. layout.Scenes.Single(s => s.Name == "Main").Items];
        main[1].WidgetId.Should().Be(ObsSceneLayoutFixtures.PopWidget);
        main[0].WidgetId.Should().BeNull();
        main[2].WidgetId.Should().BeNull();
        main[2].Children!.Should().OnlyContain(c => c.WidgetId == null);
    }

    [Fact]
    public async Task A_color_source_carries_its_css_color_and_its_size_for_both_color_kinds()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync(
            ObsSceneLayoutFixtures.AnswerWithColorSources
        );

        List<ObsLayoutItemDto> ending = [.. layout.Scenes.Single(s => s.Name == "Ending").Items];
        ObsLayoutItemDto backdrop = ending.Single(i => i.SourceName == "Backdrop");
        backdrop.InputKind.Should().Be("color_source_v3");
        backdrop.Color.Should().Be("#c04080");
        (backdrop.Transform.SourceWidth, backdrop.Transform.SourceHeight)
            .Should()
            .Be((1920d, 1080d));
        ObsLayoutItemDto banner = ending.Single(i => i.SourceName == "Banner");
        banner.InputKind.Should().Be("color_source");
        banner.Color.Should().Be("#ff000080");
        (banner.Transform.SourceWidth, banner.Transform.SourceHeight).Should().Be((640d, 120d));
    }

    [Fact]
    public async Task Only_a_color_source_carries_a_color_and_each_one_costs_one_settings_read()
    {
        (ObsControlService service, List<ObsRequest> requests) = Build(
            ObsSceneLayoutFixtures.AnswerWithColorSources
        );

        Result<ObsSceneLayoutDto> result = await service.GetSceneLayoutAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Scenes.SelectMany(s => s.Items)
            .SelectMany(i => i.Children?.Prepend(i) ?? [i])
            .Where(i => i.Color is not null)
            .Select(i => i.SourceName)
            .Should()
            .BeEquivalentTo(["Backdrop", "Banner"]);
        requests
            .Where(r => r.RequestType == "GetInputSettings")
            .Select(r => r.RequestData!["inputName"])
            .Should()
            .BeEquivalentTo(["Pop", "Chat", "Alerts", "Backdrop", "Banner"]);
    }

    [Fact]
    public async Task A_color_source_left_at_the_OBS_default_color_reports_the_default_color()
    {
        // GetInputSettings omits a setting that still holds its default, so the settings carry no "color" key.
        ObsSceneLayoutDto layout = await ReadLayoutAsync(request =>
            (request.RequestType, request.RequestData?.Values.FirstOrDefault()) switch
            {
                ("GetInputSettings", "Backdrop") => new ObsResponse(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["inputSettings"] = """{"height":1080,"width":1920}""",
                    },
                    null
                ),
                _ => ObsSceneLayoutFixtures.AnswerWithColorSources(request),
            }
        );

        ObsLayoutItemDto backdrop = layout
            .Scenes.Single(s => s.Name == "Ending")
            .Items.Single(i => i.SourceName == "Backdrop");
        backdrop.Color.Should().Be("#d1d1d1");
    }

    [Fact]
    public async Task A_failed_settings_read_leaves_the_color_source_without_a_color()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync(request =>
            Refusing("GetInputSettings", "Backdrop")(request) switch
            {
                { Ok: false } refused => refused,
                _ => ObsSceneLayoutFixtures.AnswerWithColorSources(request),
            }
        );

        ObsLayoutItemDto backdrop = layout
            .Scenes.Single(s => s.Name == "Ending")
            .Items.Single(i => i.SourceName == "Backdrop");
        backdrop.Color.Should().BeNull();
        backdrop.Transform.SourceWidth.Should().Be(1920);
    }

    [Fact]
    public async Task The_layout_never_carries_a_source_address_or_its_overlay_token()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        string json = System.Text.Json.JsonSerializer.Serialize(layout);
        json.Should().NotContain(ObsSceneLayoutFixtures.OverlayToken);
        json.Should().NotContain("nomnomz.bot/overlay");
    }

    [Fact]
    public async Task A_failing_obs_answer_fails_the_read_with_the_error_code()
    {
        IObsTransport transport = Substitute.For<IObsTransport>();
        transport
            .SendAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ObsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Failure<ObsResponse>("OBS is off.", "OBS_DISABLED")));
        ObsControlService service = new(transport);

        Result<ObsSceneLayoutDto> result = await service.GetSceneLayoutAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("OBS_DISABLED");
    }

    [Fact]
    public async Task The_whole_layout_costs_three_single_requests_and_three_batches()
    {
        List<ObsRequest> requests = [];
        IObsTransport transport = ObsSceneLayoutFixtures.Transport(requests);

        Result<ObsSceneLayoutDto> result = await new ObsControlService(
            transport
        ).GetSceneLayoutAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // GetSceneList, GetVideoSettings and GetSceneCollectionList alone; then one batch each for the scene
        // items, the group items, and the browser-source probes with every source's filters.
        transport
            .ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IObsTransport.SendAsync))
            .Should()
            .Be(3);
        transport
            .ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IObsTransport.SendBatchAsync))
            .Should()
            .Be(3);
    }

    [Fact]
    public async Task Each_source_and_scene_carries_its_filters_in_chain_order()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync();

        ObsLayoutSceneDto main = layout.Scenes.Single(s => s.Name == "Main");
        main.Filters.Should().Equal(new ObsFilterDto("Warm", "color_filter_v2", true, 0));
        main.Items[0]
            .Filters.Should()
            .Equal(
                new ObsFilterDto("Green screen", "color_key_filter_v2", true, 0),
                new ObsFilterDto("Sharpen", "sharpness_filter_v2", false, 1)
            );
        main.Items[1].Filters.Should().BeEmpty();
        main.Items[2].Children!.Should().OnlyContain(c => c.Filters!.Count == 0);
    }

    [Fact]
    public async Task A_failed_filter_read_leaves_that_source_without_filters()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync(Refusing("GetSourceFilterList", "Webcam"));

        layout.Scenes.Single(s => s.Name == "Main").Items[0].Filters.Should().BeEmpty();
        layout.Scenes.Single(s => s.Name == "Main").Filters.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_failed_settings_probe_gives_no_widget_id_on_an_otherwise_whole_layout()
    {
        ObsSceneLayoutDto layout = await ReadLayoutAsync(Refusing("GetInputSettings", "Pop"));

        ObsLayoutItemDto pop = layout.Scenes.Single(s => s.Name == "Main").Items[1];
        pop.SourceName.Should().Be("Pop");
        pop.WidgetId.Should().BeNull();
        layout.Scenes.Select(s => s.Name).Should().Equal("Ending", "Main");
        layout.Scenes.Single(s => s.Name == "Main").Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task A_failed_scene_item_read_fails_the_layout_with_obs_error()
    {
        (ObsControlService service, _) = Build(Refusing("GetSceneItemList", "Main"));

        Result<ObsSceneLayoutDto> result = await service.GetSceneLayoutAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("OBS_ERROR");
        result.ErrorMessage.Should().Contain("GetSceneItemList refused for Main");
    }

    [Fact]
    public async Task A_failed_group_read_fails_the_layout_with_obs_error()
    {
        (ObsControlService service, _) = Build(Refusing("GetGroupSceneItemList", "Overlay Group"));

        Result<ObsSceneLayoutDto> result = await service.GetSceneLayoutAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("OBS_ERROR");
        result.ErrorMessage.Should().Contain("GetGroupSceneItemList refused for Overlay Group");
    }

    [Theory]
    [InlineData("""{"sceneItems":[]}""")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("not json")]
    public void The_parser_reads_an_answer_that_is_not_an_array_as_no_items(string json)
    {
        ObsSceneLayoutParser.ParseItems(json).Should().BeEmpty();
        ObsSceneLayoutParser.ParseFilters(json).Should().BeEmpty();
    }

    [Fact]
    public async Task The_scene_item_list_reads_the_same_items_as_the_layout()
    {
        (ObsControlService service, _) = Build();

        Result<IReadOnlyList<ObsSceneItemDto>> items = await service.GetSceneItemListAsync(
            Channel,
            "Main"
        );

        items
            .Value.Should()
            .Equal(
                new ObsSceneItemDto(1, "Webcam", true, true),
                new ObsSceneItemDto(2, "Pop", true, false),
                new ObsSceneItemDto(3, "Overlay Group", true, false)
            );
    }
}
