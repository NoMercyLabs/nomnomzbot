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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves every OBS layout change reaches the dashboard as one <c>sceneLayout</c> change, and that a moving
/// item is limited to a leading and a trailing send per 100 ms window.
/// </summary>
public sealed class ObsSceneLayoutForwardingTests
{
    private static readonly Guid ChannelId = Guid.CreateVersion7();
    private static readonly Guid OtherChannelId = Guid.CreateVersion7();

    private sealed class Rig
    {
        public RecordingEventBus Bus { get; } = new();
        public FakeTimeProvider Clock { get; } = new();
        public ObsDashboardStateForwarder Forwarder { get; }

        public Rig() =>
            Forwarder = new(
                Bus,
                new ObsSceneLayoutCoalescer(
                    Bus,
                    Clock,
                    new DetachedWork(NullLogger<DetachedWork>.Instance),
                    NullLogger<ObsSceneLayoutCoalescer>.Instance
                ),
                NullLogger<ObsDashboardStateForwarder>.Instance
            );

        public Task Send(string type, string data, Guid? channel = null) =>
            Forwarder.HandleAsync(
                new ObsEventReceivedEvent
                {
                    BroadcasterId = channel ?? ChannelId,
                    ObsEventType = type,
                    DataJson = data,
                }
            );

        public List<ObsDashboardStateChangedEvent> Sent =>
            [.. Bus.Published.OfType<ObsDashboardStateChangedEvent>()];
    }

    [Theory]
    [InlineData(
        "SceneItemCreated",
        """{"sceneName":"Game","sourceName":"Cam","sceneItemId":7}""",
        "Game",
        7,
        null,
        "Cam",
        null
    )]
    [InlineData(
        "SceneItemRemoved",
        """{"sceneName":"Game","sourceName":"Cam","sceneItemId":7}""",
        "Game",
        7,
        null,
        "Cam",
        null
    )]
    [InlineData(
        "SceneItemListReindexed",
        """{"sceneName":"Game","sceneItems":[]}""",
        "Game",
        null,
        null,
        null,
        null
    )]
    [InlineData("InputCreated", """{"inputName":"Mic"}""", null, null, "Mic", null, null)]
    [InlineData("InputRemoved", """{"inputName":"Mic"}""", null, null, "Mic", null, null)]
    [InlineData(
        "InputNameChanged",
        """{"inputName":"Mic 2","oldInputName":"Mic"}""",
        null,
        null,
        "Mic 2",
        null,
        null
    )]
    [InlineData(
        "SourceFilterCreated",
        """{"sourceName":"Cam","filterName":"Blur"}""",
        null,
        null,
        null,
        "Cam",
        "Blur"
    )]
    [InlineData(
        "SourceFilterRemoved",
        """{"sourceName":"Cam","filterName":"Blur"}""",
        null,
        null,
        null,
        "Cam",
        "Blur"
    )]
    public async Task A_layout_event_sends_exactly_one_sceneLayout_with_its_fields(
        string type,
        string data,
        string? scene,
        int? item,
        string? input,
        string? source,
        string? filter
    )
    {
        Rig rig = new();

        await rig.Send(type, data);

        ObsDashboardStateChangedEvent sent = rig.Sent.Should().ContainSingle().Subject;
        sent.Kind.Should().Be("sceneLayout");
        sent.BroadcasterId.Should().Be(ChannelId);
        sent.SceneName.Should().Be(scene);
        sent.SceneItemId.Should().Be(item);
        sent.InputName.Should().Be(input);
        sent.SourceName.Should().Be(source);
        sent.FilterName.Should().Be(filter);
    }

    private const string Move = """{"sceneName":"Game","sceneItemId":7,"sceneItemTransform":{}}""";

    [Fact]
    public async Task Ten_moves_of_one_item_inside_a_window_send_a_leading_and_a_trailing_message()
    {
        Rig rig = new();

        for (int i = 0; i < 10; i++)
        {
            await rig.Send("SceneItemTransformChanged", Move);
            rig.Clock.Advance(TimeSpan.FromMilliseconds(5));
        }

        rig.Sent.Should().HaveCount(1, "only the leading move goes out inside the window");

        rig.Clock.Advance(TimeSpan.FromMilliseconds(100));

        rig.Sent.Should().HaveCount(2, "the last move goes out when the window ends");
        rig.Sent.Should().OnlyContain(e => e.Kind == "sceneLayout" && e.SceneItemId == 7);

        rig.Clock.Advance(TimeSpan.FromSeconds(1));
        rig.Sent.Should().HaveCount(2, "a quiet window sends nothing more");
    }

    [Fact]
    public async Task One_move_sends_once_and_a_later_move_opens_a_new_window()
    {
        Rig rig = new();

        await rig.Send("SceneItemTransformChanged", Move);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(150));
        rig.Sent.Should().HaveCount(1);

        await rig.Send("SceneItemTransformChanged", Move);
        rig.Sent.Should().HaveCount(2, "the new move is a leading send again");
    }

    [Fact]
    public async Task Moves_of_two_different_items_are_not_merged()
    {
        Rig rig = new();

        await rig.Send(
            "SceneItemTransformChanged",
            """{"sceneName":"Game","sceneItemId":1,"sceneItemTransform":{}}"""
        );
        await rig.Send(
            "SceneItemTransformChanged",
            """{"sceneName":"Game","sceneItemId":2,"sceneItemTransform":{}}"""
        );

        rig.Sent.Select(e => e.SceneItemId).Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public async Task A_move_in_another_channel_is_sent_with_that_channel_and_never_with_this_one()
    {
        Rig rig = new();

        await rig.Send("SceneItemTransformChanged", Move, OtherChannelId);
        await rig.Send("SceneItemTransformChanged", Move, OtherChannelId);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(100));

        rig.Sent.Should().HaveCount(2);
        rig.Sent.Should().OnlyContain(e => e.BroadcasterId == OtherChannelId);

        await rig.Send("SceneItemTransformChanged", Move);

        rig.Sent.Should()
            .ContainSingle(
                e => e.BroadcasterId == ChannelId,
                "the same item id in another channel has its own window"
            );
    }
}
