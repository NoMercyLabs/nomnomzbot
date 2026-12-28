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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// One OBS per streamer: a step from the YouTube chat works on the OBS of the Twitch channel, and a stop from
/// that chat waits for the raid like one from the Twitch chat. No channel is loaded in memory.
/// </summary>
public sealed class LinkedChannelObsStepTests : IDisposable
{
    private readonly LinkedChannelsDatabase _channels = new();
    private readonly ObsByChannel _obs = new();
    private readonly OutgoingRaidStreamGate _gate = new(
        new FakeTimeProvider(),
        NullLogger<OutgoingRaidStreamGate>.Instance
    );
    private readonly MainChannelLookup _mainChannel;
    private readonly ObsControlService _control;

    public LinkedChannelObsStepTests()
    {
        _mainChannel = MainChannelLookups.NotLoaded(_channels);
        _control = new(new MainChannelObsTransport(_obs, _mainChannel));
    }

    public void Dispose()
    {
        _gate.Dispose();
        _channels.Dispose();
    }

    [Fact]
    public async Task A_stop_from_the_linked_chat_reaches_the_main_obs_and_never_that_of_a_stranger()
    {
        ActionResult linked = await StopFromAsync(LinkedChannelsDatabase.YouTube);
        ActionResult stranger = await StopFromAsync(LinkedChannelsDatabase.UnlinkedYouTube);

        linked.Succeeded.Should().BeTrue();
        stranger.Succeeded.Should().BeTrue();
        _obs.Received.Should()
            .Equal(
                (LinkedChannelsDatabase.Twitch, "StopStream"),
                (LinkedChannelsDatabase.UnlinkedYouTube, "StopStream")
            );
    }

    [Fact]
    public async Task A_stop_from_the_linked_chat_waits_until_the_raid_of_the_main_channel_is_committed()
    {
        _gate.RaidStarted(LinkedChannelsDatabase.Twitch, new("100000013", "FriendlyFox"));

        ActionResult held = await StopFromAsync(LinkedChannelsDatabase.YouTube);

        held.Output.Should().Be("stream stop held until Twitch commits the raid");
        _obs.Received.Should().BeEmpty("the stream may only stop after the raid is committed");

        await new OutgoingRaidCommitStreamStopHandler(
            _gate,
            _control,
            NullLogger<OutgoingRaidCommitStreamStopHandler>.Instance
        ).HandleAsync(
            new()
            {
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                ToUserId = "100000013",
                ToDisplayName = "FriendlyFox",
                ToLogin = "friendlyfox",
                ViewerCount = 42,
            }
        );
        ActionResult again = await StopFromAsync(LinkedChannelsDatabase.YouTube);

        again.Output.Should().Be("stream already stopped for the committed raid");
        _obs.Received.Should().Equal((LinkedChannelsDatabase.Twitch, "StopStream"));
    }

    private Task<ActionResult> StopFromAsync(Guid channel) =>
        new ObsStreamingAction(_control, _gate, _mainChannel).ExecuteAsync(
            new()
            {
                BroadcasterId = channel,
                TriggeredByUserId = "100000001",
                TriggeredByDisplayName = "Stoney_Eagle",
                MessageId = "m1",
                RawMessage = "!stop",
            },
            new()
            {
                Type = "obs_streaming",
                Parameters = new() { ["action"] = JsonSerializer.SerializeToElement("stop") },
            }
        );

    /// <summary>Stands where OBS stands: keeps which channel's OBS got each request.</summary>
    private sealed class ObsByChannel : IObsTransport
    {
        public List<(Guid Channel, string Request)> Received { get; } = [];

        public Task<Result<ObsResponse>> SendAsync(
            Guid broadcasterId,
            Guid commandId,
            ObsRequest request,
            CancellationToken ct = default
        )
        {
            Received.Add((broadcasterId, request.RequestType));
            return Task.FromResult(Result.Success(new ObsResponse(true, null, null)));
        }

        public Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
            Guid broadcasterId,
            Guid commandId,
            ObsRequestBatch batch,
            CancellationToken ct = default
        ) => throw new NotSupportedException("no batch step in these tests");
    }
}
