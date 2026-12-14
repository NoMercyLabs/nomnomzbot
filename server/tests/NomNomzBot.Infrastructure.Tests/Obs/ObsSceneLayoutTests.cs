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

    private static (ObsControlService Service, List<ObsRequest> Requests) Build()
    {
        List<ObsRequest> requests = [];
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
                return Task.FromResult(Result.Success(ObsSceneLayoutFixtures.Answer(request)));
            });
        return (new(transport), requests);
    }

    private static async Task<ObsSceneLayoutDto> ReadLayoutAsync()
    {
        (ObsControlService service, _) = Build();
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
}
