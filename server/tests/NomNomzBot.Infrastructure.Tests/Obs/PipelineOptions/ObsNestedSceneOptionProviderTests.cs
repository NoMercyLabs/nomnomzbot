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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs.Pipeline;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs.PipelineOptions;

/// <summary>
/// The nested-scene picker lists the scenes the scene layout shows as a layer inside another scene, and nothing else:
/// not a plain source, not a group, not a scene that stands alone.
/// </summary>
public sealed class ObsNestedSceneOptionProviderTests
{
    private static readonly Guid Broadcaster = Guid.NewGuid();
    private static readonly PaginationParams FirstPage = new(Page: 1, PageSize: 25);
    private static readonly ObsItemTransformDto Transform = new(
        0,
        0,
        1,
        1,
        0,
        5,
        "OBS_BOUNDS_NONE",
        0,
        0,
        0,
        0,
        0,
        0,
        0,
        0,
        0,
        0,
        0
    );

    private static ObsLayoutItemDto Item(string name, string? inputKind, bool isGroup = false) =>
        new(1, name, inputKind, isGroup, true, false, "OBS_BLEND_NORMAL", Transform, null);

    private static ObsLayoutSceneDto Scene(string name, params ObsLayoutItemDto[] items) =>
        new(name, items);

    private static IObsControlService WithLayout(params ObsLayoutSceneDto[] scenes)
    {
        IObsControlService obs = Substitute.For<IObsControlService>();
        obs.GetSceneLayoutAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ObsSceneLayoutDto(new(1920, 1080), null, scenes)));
        return obs;
    }

    private static PipelineOptionQuery Ask(string? search = null, string? value = null) =>
        new(search, value, FirstPage, null);

    [Fact]
    public async Task Lists_only_the_scenes_placed_as_a_layer_inside_another_scene()
    {
        IObsControlService obs = WithLayout(
            Scene(
                "Control",
                Item("Webcam", "dshow_input"),
                Item("Ending", null),
                Item("BRB", null),
                Item("Chat group", null, isGroup: true)
            ),
            Scene("Ending", Item("Credits", "text_gdiplus")),
            Scene("BRB"),
            Scene("Standalone")
        );

        Result<PipelineOptionListResult> result = await new ObsNestedSceneOptionProvider(
            obs
        ).GetOptionsAsync(Broadcaster, Ask());

        result.Value.Items.Select(i => i.Value).Should().Equal("BRB", "Ending");
        result.Value.Items.Select(i => i.SecondaryText).Should().Equal("in Control", "in Control");
        result.Value.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task A_scene_in_several_hosts_names_every_host()
    {
        IObsControlService obs = WithLayout(
            Scene("Control", Item("Ending", null)),
            Scene("Next", Item("Ending", null)),
            Scene("Ending")
        );

        Result<PipelineOptionListResult> result = await new ObsNestedSceneOptionProvider(
            obs
        ).GetOptionsAsync(Broadcaster, Ask());

        result.Value.Items.Select(i => i.Value).Should().Equal("Ending");
        result.Value.Items.Single().SecondaryText.Should().Be("in Control, Next");
    }

    [Fact]
    public async Task A_scene_inside_a_group_is_listed_with_the_host_scene_of_the_group()
    {
        ObsLayoutItemDto group = Item("Overlays", null, isGroup: true) with
        {
            Children = [Item("Ending", null)],
        };
        IObsControlService obs = WithLayout(Scene("Control", group), Scene("Ending"));

        Result<PipelineOptionListResult> result = await new ObsNestedSceneOptionProvider(
            obs
        ).GetOptionsAsync(Broadcaster, Ask());

        result.Value.Items.Select(i => i.Value).Should().Equal("Ending");
        result.Value.Items.Single().SecondaryText.Should().Be("in Control");
    }

    [Fact]
    public async Task A_layer_that_names_no_scene_is_not_listed()
    {
        IObsControlService obs = WithLayout(Scene("Control", Item("Ghost", null)), Scene("Ending"));

        Result<PipelineOptionListResult> result = await new ObsNestedSceneOptionProvider(
            obs
        ).GetOptionsAsync(Broadcaster, Ask());

        result.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_and_value_lookup_narrow_the_list()
    {
        IObsControlService obs = WithLayout(
            Scene("Control", Item("Ending", null), Item("BRB", null)),
            Scene("Ending"),
            Scene("BRB")
        );
        ObsNestedSceneOptionProvider provider = new(obs);

        Result<PipelineOptionListResult> searched = await provider.GetOptionsAsync(
            Broadcaster,
            Ask(search: "br")
        );
        Result<PipelineOptionListResult> looked = await provider.GetOptionsAsync(
            Broadcaster,
            Ask(value: "Ending")
        );

        searched.Value.Items.Select(i => i.Value).Should().Equal("BRB");
        looked.Value.Items.Select(i => i.Value).Should().Equal("Ending");
    }

    [Fact]
    public async Task Is_unavailable_with_the_reason_when_obs_is_not_connected()
    {
        IObsControlService obs = Substitute.For<IObsControlService>();
        obs.GetSceneLayoutAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<ObsSceneLayoutDto>("OBS is not connected.", "OBS_NOT_CONNECTED")
            );

        Result<PipelineOptionListResult> result = await new ObsNestedSceneOptionProvider(
            obs
        ).GetOptionsAsync(Broadcaster, Ask());

        result.Value.SourceAvailable.Should().BeFalse();
        result.Value.UnavailableReason.Should().Be("OBS is not connected.");
    }

    [Fact]
    public void Serves_the_nested_scene_kind()
    {
        new ObsNestedSceneOptionProvider(Substitute.For<IObsControlService>())
            .Kind.Should()
            .Be(PipelineActionFieldKind.ObsNestedScene);
    }
}
