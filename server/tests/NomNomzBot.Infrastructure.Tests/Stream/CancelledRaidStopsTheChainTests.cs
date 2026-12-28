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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream;

/// <summary>
/// A saved !raid flow waits inside start_raid and then ends the stream. When the raid is canceled in that wait,
/// nobody left, so the stream must keep running. The gate, the steps, the handlers and the engine are the real
/// ones; Twitch, OBS and the clock are faked.
/// </summary>
public sealed class CancelledRaidStopsTheChainTests
{
    private const string FirstTarget = "100000013";
    private const string SecondTarget = "100000014";
    private const string CancelledText = "The raid was canceled.";
    private const string RaidThenStopGraph = """
        {"steps":[
          {"action":{"type":"start_raid","target":"100000013","delay_seconds":88}},
          {"action":{"type":"obs_streaming","action":"stop"}}
        ]}
        """;
    private static readonly Guid Channel = Guid.Parse("019f2b00-4444-7000-8000-000000000002");
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(30);

    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 27, 19, 0, 0, TimeSpan.Zero)
    );
    private readonly ITwitchRaidsApi _twitch = Substitute.For<ITwitchRaidsApi>();
    private readonly ITwitchStreamsApi _streams = Substitute.For<ITwitchStreamsApi>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly IObsControlService _obs = Substitute.For<IObsControlService>();
    private readonly TaskCompletionSource _raidSent = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly OutgoingRaidStreamGate _gate;
    private readonly OutgoingRaidLifecycleHandler _lifecycle;
    private readonly StartRaidAction _startRaid;
    private readonly ObsStreamingAction _streaming;

    public CancelledRaidStopsTheChainTests()
    {
        _gate = new(_clock, NullLogger<OutgoingRaidStreamGate>.Instance);
        _lifecycle = new(_gate);
        _streaming = new(_obs, _gate, Platform.MainChannelLookups.OwnChannels());
        _startRaid = new(
            _twitch,
            Substitute.For<ITwitchUsersApi>(),
            _streams,
            _bus,
            NullLogger<StartRaidAction>.Instance,
            TestMentionTargets.LoginsOnly(),
            _gate,
            Substitute.For<IApplicationDbContext>()
        );
        _twitch
            .StartRaidAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TwitchRaid(DateTimeOffset.UnixEpoch, false)));
        _twitch.CancelRaidAsync(Channel, Arg.Any<CancellationToken>()).Returns(Result.Success());
        // A failed live check never blocks a raid.
        _streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPage<TwitchStream>>("Twitch is unreachable"));
        _bus.PublishAsync(Arg.Any<RaidSentEvent>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await _lifecycle.HandleAsync(call.Arg<RaidSentEvent>());
                _raidSent.TrySetResult();
            });
        _obs.SetStreamingAsync(Arg.Any<Guid>(), Arg.Any<ObsToggle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
    }

    [Fact]
    public async Task ARaidCanceledHalfwayTheWait_EndsTheRunAtOnce_AndTheStreamKeepsRunning()
    {
        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult((string)call[0]));
        PipelineEngine engine = new(
            AuthTestBuilder.NewContext(),
            Substitute.For<IChannelRegistry>(),
            [_startRaid, _streaming],
            [],
            templates,
            NullLogger<PipelineEngine>.Instance,
            _clock
        );

        Task<PipelineExecutionResult> run = engine.ExecuteAsync(
            new()
            {
                BroadcasterId = Channel,
                PipelineJson = RaidThenStopGraph,
                TriggeredByUserId = "100000001",
                TriggeredByDisplayName = "Stoney_Eagle",
            }
        );
        await _raidSent.Task.WaitAsync(TestLimit);
        _clock.Advance(TimeSpan.FromSeconds(40));
        await _lifecycle.HandleAsync(Unraid(FirstTarget));
        PipelineExecutionResult result = await run.WaitAsync(TestLimit);

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        result.FailureReply.Should().Be(CancelledText);
        StepExecutionLog step = result.StepLogs.Should().ContainSingle().Subject;
        step.ActionType.Should().Be("start_raid");
        step.ErrorMessage.Should().Be(CancelledText);
        StopCalls().Should().Be(0);
    }

    [Fact]
    public async Task ARaidThatIsNotCanceled_WaitsTheWholeTime_AndGoesOn()
    {
        PipelineExecutionContext run = Context();

        Task<ActionResult> raid = _startRaid.ExecuteAsync(run, Raid(FirstTarget, delaySeconds: 88));
        _clock.Advance(TimeSpan.FromSeconds(87));
        raid.IsCompleted.Should().BeFalse("one second of the wait is left");
        _clock.Advance(TimeSpan.FromSeconds(1));
        ActionResult waited = await raid.WaitAsync(TestLimit);
        ActionResult stop = await _streaming.ExecuteAsync(run, StopStream());

        waited.Succeeded.Should().BeTrue();
        stop.Output.Should().Be("stream stop held until Twitch commits the raid");
    }

    [Fact]
    public async Task ACanceledRaidStartedAgainToAnotherChannel_EndsOnlyTheFirstRun()
    {
        PipelineExecutionContext firstRun = Context();
        PipelineExecutionContext secondRun = Context();
        Task<ActionResult> first = _startRaid.ExecuteAsync(
            firstRun,
            Raid(FirstTarget, delaySeconds: 88)
        );
        _clock.Advance(TimeSpan.FromSeconds(10));
        _gate.RaidCancelled(Channel);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Task<ActionResult> second = _startRaid.ExecuteAsync(
            secondRun,
            Raid(SecondTarget, delaySeconds: 88)
        );

        // Twitch reports the cancel of the first raid only now.
        await _lifecycle.HandleAsync(Unraid(FirstTarget));
        ActionResult firstResult = await first.WaitAsync(TestLimit);
        ActionResult firstRunStop = await _streaming.ExecuteAsync(firstRun, StopStream());
        _clock.Advance(TimeSpan.FromSeconds(88));
        ActionResult secondResult = await second.WaitAsync(TestLimit);
        await _streaming.ExecuteAsync(secondRun, StopStream());

        firstResult.ErrorMessage.Should().Be(CancelledText);
        firstRunStop.ErrorMessage.Should().Be(CancelledText);
        secondResult.Succeeded.Should().BeTrue();
        StopCalls().Should().Be(0);
        _gate
            .RaidCommitted(Channel, new(SecondTarget, "SecondFox"))
            .Should()
            .BeTrue("the second run asked to stop the stream when its raid leaves");
    }

    [Fact]
    public async Task ACancelRaidStep_EndsTheWaitOfWaitUntilRaidFires()
    {
        PipelineExecutionContext run = Context();
        await _startRaid.ExecuteAsync(run, Raid(FirstTarget, delaySeconds: 0));
        WaitUntilRaidFiresAction waitUntilRaidFires = new(
            NullLogger<WaitUntilRaidFiresAction>.Instance,
            _gate
        );

        Task<ActionResult> wait = waitUntilRaidFires.ExecuteAsync(
            run,
            new() { Type = "wait_until_raid_fires", Parameters = new() }
        );
        wait.IsCompleted.Should().BeFalse("the raid is still counting down");
        ActionResult cancel = await new CancelRaidAction(
            _twitch,
            AuthTestBuilder.NewContext(),
            _gate
        ).ExecuteAsync(Context(), new() { Type = "cancel_raid", Parameters = new() });
        ActionResult waited = await wait.WaitAsync(TestLimit);

        cancel.Succeeded.Should().BeTrue();
        waited.Succeeded.Should().BeFalse();
        waited.ErrorMessage.Should().Be(CancelledText);
    }

    private int StopCalls() =>
        _obs.ReceivedCalls()
            .Count(call =>
                call.GetMethodInfo().Name == nameof(IObsControlService.SetStreamingAsync)
            );

    private static PipelineExecutionContext Context() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "100000001",
            TriggeredByDisplayName = "Stoney_Eagle",
            MessageId = "m1",
            RawMessage = "!raid",
        };

    private static ActionDefinition Raid(string target, int delaySeconds) =>
        new()
        {
            Type = "start_raid",
            Parameters = new()
            {
                ["target"] = JsonSerializer.SerializeToElement(target),
                ["delay_seconds"] = JsonSerializer.SerializeToElement(delaySeconds),
            },
        };

    private static ActionDefinition StopStream() =>
        new()
        {
            Type = "obs_streaming",
            Parameters = new() { ["action"] = JsonSerializer.SerializeToElement("stop") },
        };

    private static ModerationActionTakenEvent Unraid(string targetUserId) =>
        new()
        {
            BroadcasterId = Channel,
            ChannelId = "100000001",
            ModeratorId = "100000001",
            TargetUserId = targetUserId,
            ActionType = "unraid",
            Reason = null,
        };
}
