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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>When OBS closes, the open dashboards of that channel hear it at once; nobody else does.</summary>
public sealed class ObsConnectionLostBroadcastHandlerTests
{
    [Fact]
    public async Task A_closed_link_tells_the_dashboards_that_nothing_is_running()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        Guid channel = Guid.CreateVersion7();

        await new ObsConnectionLostBroadcastHandler(
            notifier,
            Controllers.ApiTestDbContext.New()
        ).HandleAsync(new() { BroadcasterId = channel });

        await notifier
            .Received(1)
            .SendObsLiveStateAsync(
                channel.ToString(),
                Arg.Is<ObsLiveStateDto>(state =>
                    state.BroadcasterId == channel.ToString()
                    && !state.Streaming
                    && !state.Recording
                    && state.Timestamp.Length > 0
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_event_without_a_channel_never_reaches_the_hub()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();

        await new ObsConnectionLostBroadcastHandler(
            notifier,
            Controllers.ApiTestDbContext.New()
        ).HandleAsync(new() { BroadcasterId = Guid.Empty });

        await notifier
            .DidNotReceive()
            .SendObsLiveStateAsync(
                Arg.Any<string>(),
                Arg.Any<ObsLiveStateDto>(),
                Arg.Any<CancellationToken>()
            );
    }
}
