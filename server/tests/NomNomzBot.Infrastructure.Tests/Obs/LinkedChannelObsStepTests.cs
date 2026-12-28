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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Vts;
using NomNomzBot.Infrastructure.Vts.PipelineActions;
using NomNomzBot.Infrastructure.Vts.Transport;
using NSubstitute;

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

    [Fact]
    public async Task A_scene_and_a_source_step_from_the_linked_chat_change_the_main_obs()
    {
        ActionResult scene = await new ObsSwitchSceneAction(_control).ExecuteAsync(
            InChat(LinkedChannelsDatabase.YouTube),
            Step("obs_switch_scene", ("scene", "Game"))
        );
        ActionResult source = await new ObsSetSourceAction(_control).ExecuteAsync(
            InChat(LinkedChannelsDatabase.YouTube),
            Step("obs_set_source", ("scene", "Game"), ("source", "Webcam"), ("visible", "false"))
        );

        scene.Succeeded.Should().BeTrue(scene.ErrorMessage);
        source.Succeeded.Should().BeTrue(source.ErrorMessage);
        _obs.Received.Should()
            .Equal(
                (LinkedChannelsDatabase.Twitch, "SetCurrentProgramScene"),
                (LinkedChannelsDatabase.Twitch, "GetSceneItemId"),
                (LinkedChannelsDatabase.Twitch, "SetSceneItemEnabled")
            );
    }

    [Fact]
    public async Task The_broadcast_right_is_asked_on_the_chat_the_person_wrote_in()
    {
        Guid linkedModerator = Guid.CreateVersion7();
        Guid mainModerator = Guid.CreateVersion7();
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                linkedModerator,
                LinkedChannelsDatabase.YouTube,
                ObsBroadcastRequests.ActionKey,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(true));
        authorization
            .AuthorizeActionAsync(
                mainModerator,
                LinkedChannelsDatabase.Twitch,
                ObsBroadcastRequests.ActionKey,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(true));
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton(authorization)
            .BuildServiceProvider();
        OutboundSanctionAccessor sanctions = new();
        ObsControlService guarded = new(
            new BroadcastGuardedObsTransport(
                new MainChannelObsTransport(_obs, _mainChannel),
                new ObsBroadcastRight(
                    sanctions,
                    services.GetRequiredService<IServiceScopeFactory>()
                )
            )
        );

        Result allowed = await StartStreamAsync(guarded, sanctions, linkedModerator);
        Result refused = await StartStreamAsync(guarded, sanctions, mainModerator);

        allowed.IsSuccess.Should().BeTrue(allowed.ErrorMessage);
        refused.ErrorCode.Should().Be("FORBIDDEN");
        _obs.Received.Should().Equal((LinkedChannelsDatabase.Twitch, "StartStream"));
    }

    [Fact]
    public async Task A_model_step_from_the_linked_chat_changes_the_main_avatar_and_never_that_of_a_stranger()
    {
        VtsByChannel avatar = new();
        VtsLoadModelAction action = new(
            new VtsControlService(new MainChannelVtsTransport(avatar, _mainChannel))
        );

        ActionResult linked = await action.ExecuteAsync(
            InChat(LinkedChannelsDatabase.YouTube),
            Step("vts_load_model", ("model", "Fox"))
        );
        ActionResult stranger = await action.ExecuteAsync(
            InChat(LinkedChannelsDatabase.UnlinkedYouTube),
            Step("vts_load_model", ("model", "Fox"))
        );

        linked.Succeeded.Should().BeTrue(linked.ErrorMessage);
        stranger.Succeeded.Should().BeTrue(stranger.ErrorMessage);
        avatar
            .Received.Should()
            .Equal(
                (LinkedChannelsDatabase.Twitch, "ModelLoadRequest"),
                (LinkedChannelsDatabase.UnlinkedYouTube, "ModelLoadRequest")
            );
    }

    private static async Task<Result> StartStreamAsync(
        ObsControlService control,
        OutboundSanctionAccessor sanctions,
        Guid actor
    )
    {
        using IDisposable sanction = sanctions.Begin(
            OutboundSanction.UserAction(ObsBroadcastRequests.ActionKey, actor)
        );
        return await control.SetStreamingAsync(LinkedChannelsDatabase.YouTube, ObsToggle.Start);
    }

    private static PipelineExecutionContext InChat(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            TriggeredByUserId = "100000001",
            TriggeredByDisplayName = "Stoney_Eagle",
            MessageId = "m1",
            RawMessage = "!scene",
        };

    private static ActionDefinition Step(
        string type,
        params (string Name, string Value)[] fields
    ) =>
        new()
        {
            Type = type,
            Parameters = fields.ToDictionary(
                field => field.Name,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };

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
            // OBS answers an item lookup with the numeric id of the item in the scene.
            Dictionary<string, object?>? data = request.RequestType switch
            {
                "GetSceneItemId" => new() { ["sceneItemId"] = 7 },
                _ => null,
            };
            return Task.FromResult(Result.Success(new ObsResponse(true, data, null)));
        }

        public Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
            Guid broadcasterId,
            Guid commandId,
            ObsRequestBatch batch,
            CancellationToken ct = default
        ) => throw new NotSupportedException("no batch step in these tests");
    }

    /// <summary>Stands where VTube Studio stands: keeps which channel's avatar got each request.</summary>
    private sealed class VtsByChannel : IVtsTransport
    {
        public List<(Guid Channel, string Request)> Received { get; } = [];

        public Task<Result<string>> RequestAsync(
            Guid broadcasterId,
            string requestType,
            string? dataJson,
            CancellationToken ct = default
        )
        {
            Received.Add((broadcasterId, requestType));
            return Task.FromResult(Result.Success("{}"));
        }
    }
}
