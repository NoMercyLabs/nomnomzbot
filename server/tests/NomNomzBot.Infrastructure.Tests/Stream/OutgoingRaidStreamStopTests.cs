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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream;

/// <summary>
/// Stoney, 2026-12-22: "my stream may only be stopped AFTER the raid has been committed, not before". His
/// saved !raid pipeline ends with obs_streaming stop and stopped the stream 9 s before Twitch committed the
/// raid. These tests run the real OBS steps, the real gate and the real raid handlers; only OBS is faked.
/// </summary>
public sealed class OutgoingRaidStreamStopTests
{
    private static readonly Guid Channel = Guid.Parse("019f2b00-4444-7000-8000-000000000001");
    private static readonly TimeSpan RaidWindow = TimeSpan.FromSeconds(
        StartRaidAction.TwitchRaidWindowSeconds
    );

    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 22, 19, 18, 34, TimeSpan.Zero)
    );
    private readonly ListLogger<OutgoingRaidStreamGate> _gateLog = new();
    private readonly IObsControlService _obs = Substitute.For<IObsControlService>();
    private readonly OutgoingRaidStreamGate _gate;
    private readonly OutgoingRaidLifecycleHandler _lifecycle;
    private readonly OutgoingRaidCommitStreamStopHandler _commit;

    public OutgoingRaidStreamStopTests()
    {
        _gate = new(_clock, _gateLog);
        _lifecycle = new(_gate);
        _commit = new(_gate, _obs, NullLogger<OutgoingRaidCommitStreamStopHandler>.Instance);
        _obs.SetStreamingAsync(Arg.Any<Guid>(), Arg.Any<ObsToggle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _obs.RequestAsync(Arg.Any<Guid>(), Arg.Any<ObsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ObsResponse(true, null, null)));
    }

    [Fact]
    public async Task StopDuringTheRaidCountdown_WaitsAndStopsOnceTwitchCommitsTheRaid()
    {
        await StartRaidAsync();

        ActionResult step = await RunStreamingAsync("stop");

        step.Succeeded.Should().BeTrue();
        step.Output.Should().Be("stream stop held until Twitch commits the raid");
        StopCalls().Should().Be(0, "the stream must keep running until the raid is committed");

        await CommitRaidAsync();

        StopCalls().Should().Be(1, "the commit signal runs the held stop");
    }

    [Fact]
    public async Task StopDuringTheRaidCountdown_NoCommitInsideTheRaidWindow_LeavesTheStreamRunning()
    {
        await StartRaidAsync();
        ActionResult step = await RunStreamingAsync("stop");

        _clock.Advance(RaidWindow);
        await CommitRaidAsync();

        step.Succeeded.Should().BeTrue();
        StopCalls().Should().Be(0);
        _gateLog
            .Entries.Should()
            .ContainSingle(entry =>
                entry.Level == LogLevel.Information && entry.Message.Contains("did not commit")
            );
    }

    [Fact]
    public async Task StopDuringTheRaidCountdown_CancelledRaid_LeavesTheStreamRunning()
    {
        await StartRaidAsync();
        await RunStreamingAsync("stop");

        await _lifecycle.HandleAsync(Unraid());
        await CommitRaidAsync();

        StopCalls().Should().Be(0);
        _gateLog
            .Entries.Should()
            .ContainSingle(entry =>
                entry.Level == LogLevel.Information && entry.Message.Contains("was cancelled")
            );
    }

    [Fact]
    public async Task StopWithNoRaid_StopsAtOnce()
    {
        ActionResult step = await RunStreamingAsync("stop");

        step.Output.Should().Be("streaming stop");
        StopCalls().Should().Be(1);
    }

    [Fact]
    public async Task CommittedFlowStop_AfterTheHeldStopRan_IsACalmNoOp()
    {
        await StartRaidAsync();
        await RunStreamingAsync("stop");
        await CommitRaidAsync();

        ActionResult committedFlowStop = await RunStreamingAsync("stop");
        ActionResult toggle = await RunStreamingAsync("toggle");

        committedFlowStop.Succeeded.Should().BeTrue();
        committedFlowStop.Output.Should().Be("stream already stopped for the committed raid");
        toggle.Output.Should().Be("stream already stopped for the committed raid");
        StopCalls().Should().Be(1, "the stream is stopped once");
        _obs.ReceivedCalls()
            .Count(call =>
                call.GetMethodInfo().Name == nameof(IObsControlService.SetStreamingAsync)
            )
            .Should()
            .Be(1, "a toggle after the stop would start the stream again");
    }

    [Fact]
    public async Task CommittedFlowStop_WithNoHeldStop_StopsOnceAndASecondStopIsANoOp()
    {
        await StartRaidAsync();
        await CommitRaidAsync();

        ActionResult first = await RunStreamingAsync("stop");
        ActionResult second = await RunStreamingAsync("stop");

        first.Output.Should().Be("streaming stop");
        second.Output.Should().Be("stream already stopped for the committed raid");
        StopCalls().Should().Be(1);
    }

    [Fact]
    public async Task RawStopStreamRequestDuringTheCountdown_WaitsForTheCommit()
    {
        await StartRaidAsync();

        ActionResult step = await new ObsRequestAction(
            _obs,
            _gate,
            MainChannelLookups.OwnChannels()
        ).ExecuteAsync(Context(), Action("obs_request", ("request_type", "StopStream")));

        step.Output.Should().Be("stream stop held until Twitch commits the raid");
        await _obs.DidNotReceive()
            .RequestAsync(Arg.Any<Guid>(), Arg.Any<ObsRequest>(), Arg.Any<CancellationToken>());

        await CommitRaidAsync();

        StopCalls().Should().Be(1);
    }

    [Fact]
    public async Task BatchWithAStreamStopDuringTheCountdown_RunsTheRestNowAndHoldsOnlyTheStop()
    {
        IReadOnlyList<ObsRequest>? sent = null;
        _obs.RequestBatchAsync(
                Arg.Any<Guid>(),
                Arg.Do<ObsRequestBatch>(batch => sent = batch.Requests),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<ObsResponse>>([new ObsResponse(true, null, null)])
            );
        await StartRaidAsync();
        ActionDefinition batch = new()
        {
            Type = "obs_request_batch",
            Parameters = new()
            {
                ["requests"] = JsonSerializer.SerializeToElement(
                    new[]
                    {
                        new { request_type = "SetCurrentProgramScene" },
                        new { request_type = "StopStream" },
                    }
                ),
            },
        };

        ActionResult step = await new ObsRequestBatchAction(
            _obs,
            _gate,
            MainChannelLookups.OwnChannels()
        ).ExecuteAsync(Context(), batch);

        step.Output.Should()
            .Be("batch ok (1 requests); stream stop held until Twitch commits the raid");
        sent.Should().ContainSingle().Which.RequestType.Should().Be("SetCurrentProgramScene");
        StopCalls().Should().Be(0);

        await CommitRaidAsync();

        StopCalls().Should().Be(1);
    }

    private Task StartRaidAsync() =>
        _lifecycle.HandleAsync(
            new RaidSentEvent
            {
                BroadcasterId = Channel,
                ToUserId = "100000013",
                ToDisplayName = "FriendlyFox",
            }
        );

    private Task CommitRaidAsync() =>
        _commit.HandleAsync(
            new OutgoingRaidEvent
            {
                BroadcasterId = Channel,
                ToUserId = "100000013",
                ToDisplayName = "FriendlyFox",
                ToLogin = "friendlyfox",
                ViewerCount = 42,
            }
        );

    private static ModerationActionTakenEvent Unraid() =>
        new()
        {
            BroadcasterId = Channel,
            ChannelId = "100000001",
            ModeratorId = "100000001",
            TargetUserId = "100000013",
            ActionType = "unraid",
            Reason = null,
        };

    private Task<ActionResult> RunStreamingAsync(string verb) =>
        new ObsStreamingAction(_obs, _gate, MainChannelLookups.OwnChannels()).ExecuteAsync(
            Context(),
            Action("obs_streaming", ("action", verb))
        );

    private int StopCalls() =>
        _obs.ReceivedCalls()
            .Count(call =>
                call.GetMethodInfo().Name == nameof(IObsControlService.SetStreamingAsync)
                && call.GetArguments()[1] is ObsToggle.Stop
            );

    private static PipelineExecutionContext Context() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "100000001",
            TriggeredByDisplayName = "Stoney_Eagle",
            MessageId = "m1",
            RawMessage = "!raid friendlyfox",
        };

    private static ActionDefinition Action(string type, (string Key, string Value) parameter) =>
        new()
        {
            Type = type,
            Parameters = new()
            {
                [parameter.Key] = JsonSerializer.SerializeToElement(parameter.Value),
            },
        };
}
