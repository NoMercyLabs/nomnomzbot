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
using NomNomzBot.Application.Abstractions.Eventing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Games;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Games;

/// <summary>
/// The start gate: a round opens only when its overlay is connected, and — with the OBS bridge up — when the OBS
/// source that shows it is on stream. Every refusal carries its own code and warns the streamer.
/// </summary>
public sealed class LiveGameStartGateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly Guid Widget = Guid.Parse("0192a000-0000-7000-8000-0000000000e2");

    private sealed class Rig
    {
        public IOverlayPresenceRegistry Presence { get; } =
            Substitute.For<IOverlayPresenceRegistry>();
        public IObsBridgeRegistry Bridges { get; } = Substitute.For<IObsBridgeRegistry>();
        public IObsControlService Obs { get; } = Substitute.For<IObsControlService>();
        public IRealTimeNotifier Notifier { get; } = Substitute.For<IRealTimeNotifier>();

        public Rig(
            bool attached = true,
            bool bridgeUp = false,
            ObsSourceStreamState? streamState = null,
            bool sourceInObs = true
        )
        {
            Presence.IsWidgetAttached(Channel, Widget).Returns(attached);
            Bridges
                .GetStatusAsync(Channel, Arg.Any<CancellationToken>())
                .Returns(new ObsBridgeStatusDto(bridgeUp ? 1 : 0, bridgeUp, null));
            Obs.GetBrowserSourcesAsync(Channel, Arg.Any<CancellationToken>())
                .Returns(
                    Result.Success<IReadOnlyList<ObsBrowserSourceDto>>(
                        sourceInObs
                            ?
                            [
                                new(
                                    "Drop",
                                    $"http://x/overlay?widgetId={Widget}&token=t",
                                    true,
                                    true
                                ),
                            ]
                            : []
                    )
                );
            Obs.IsSourceOnStreamAsync(Channel, "Drop", Arg.Any<CancellationToken>())
                .Returns(Result.Success(streamState ?? ObsSourceStreamState.OnStream));
        }

        public FakeTimeProvider Clock { get; } = new();

        private LiveGameBlockedWarnings? _warnings;

        public LiveGameStartGate Gate =>
            new(
                Presence,
                Bridges,
                Obs,
                Notifier,
                _warnings ??= new(Clock),
                NullLogger<LiveGameStartGate>.Instance
            );
    }

    [Fact]
    public async Task An_overlay_that_is_not_connected_blocks_the_start_and_warns_the_streamer()
    {
        Rig rig = new(attached: false);

        Result result = await rig.Gate.CheckAsync(Channel, "Drop", Widget);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(LiveGameStartGate.OverlayNotConnected);
        await rig
            .Notifier.Received(1)
            .NotifyChannelAsync(
                Channel.ToString(),
                LiveGameStartGate.BlockedEvent,
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_game_with_no_overlay_widget_cannot_start()
    {
        Rig rig = new();

        Result result = await rig.Gate.CheckAsync(Channel, "Drop", null);

        result.ErrorCode.Should().Be(LiveGameStartGate.OverlayNotConnected);
    }

    [Fact]
    public async Task With_the_bridge_down_a_connected_overlay_is_enough()
    {
        Rig rig = new(attached: true, bridgeUp: false);

        Result result = await rig.Gate.CheckAsync(Channel, "Drop", Widget);

        result.IsSuccess.Should().BeTrue();
        await rig.Obs.DidNotReceiveWithAnyArgs().IsSourceOnStreamAsync(default, default!, default);
        await rig
            .Notifier.DidNotReceiveWithAnyArgs()
            .NotifyChannelAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task With_the_bridge_up_a_source_on_stream_starts_the_game()
    {
        Rig rig = new(bridgeUp: true, streamState: ObsSourceStreamState.OnStream);

        (await rig.Gate.CheckAsync(Channel, "Drop", Widget)).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(ObsSourceStreamState.PreviewOnly)]
    [InlineData(ObsSourceStreamState.SceneNotLive)]
    public async Task With_the_bridge_up_a_source_that_is_not_on_stream_blocks_the_start(
        ObsSourceStreamState state
    )
    {
        Rig rig = new(bridgeUp: true, streamState: state);

        Result result = await rig.Gate.CheckAsync(Channel, "Drop", Widget);

        result.ErrorCode.Should().Be(LiveGameStartGate.OverlayNotOnStream);
        await rig
            .Notifier.Received(1)
            .NotifyChannelAsync(
                Channel.ToString(),
                LiveGameStartGate.BlockedEvent,
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task With_the_bridge_up_an_overlay_that_maps_to_no_obs_source_is_unknown_and_starts()
    {
        Rig rig = new(bridgeUp: true, sourceInObs: false);

        Result result = await rig.Gate.CheckAsync(Channel, "Drop", Widget);

        result.IsSuccess.Should().BeTrue();
        await rig
            .Notifier.DidNotReceiveWithAnyArgs()
            .NotifyChannelAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Repeated_refusals_warn_once_per_window_and_again_after_it_or_for_another_reason()
    {
        Rig rig = new(attached: false);
        LiveGameStartGate gate = rig.Gate;

        for (int i = 0; i < 5; i++)
            (await gate.CheckAsync(Channel, "Drop", Widget)).IsFailure.Should().BeTrue();
        await rig
            .Notifier.Received(1)
            .NotifyChannelAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()
            );

        rig.Clock.Advance(LiveGameBlockedWarnings.Window + TimeSpan.FromSeconds(1));
        await gate.CheckAsync(Channel, "Drop", Widget);
        await rig
            .Notifier.Received(2)
            .NotifyChannelAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()
            );

        rig.Presence.IsWidgetAttached(Channel, Widget).Returns(true);
        rig.Bridges.GetStatusAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(new ObsBridgeStatusDto(1, true, null));
        rig.Obs.IsSourceOnStreamAsync(Channel, "Drop", Arg.Any<CancellationToken>())
            .Returns(Result.Success(ObsSourceStreamState.SceneNotLive));
        (await gate.CheckAsync(Channel, "Drop", Widget))
            .ErrorCode.Should()
            .Be(LiveGameStartGate.OverlayNotOnStream);
        await rig
            .Notifier.Received(3)
            .NotifyChannelAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()
            );
    }
}
