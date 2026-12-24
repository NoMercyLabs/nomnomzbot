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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// A person who may not start or stop the stream cannot make OBS do it, whichever request carries it, and
/// nothing reaches OBS. The channel's own runs, which have no person behind them, keep working.
/// </summary>
public sealed class BroadcastGuardedObsTransportTests
{
    private const string BroadcastRight = "obs:control:broadcast";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d020");
    private static readonly Guid Helper = Guid.Parse("0192a000-0000-7000-8000-00000000d021");
    private static readonly OutboundSanctionAccessor Sanctions = new();

    /// <summary>Stands where OBS stands: keeps each request that got through.</summary>
    private sealed class RecordingObs : IObsTransport
    {
        public List<string> Received { get; } = [];

        public Task<Result<ObsResponse>> SendAsync(
            Guid broadcasterId,
            Guid commandId,
            ObsRequest request,
            CancellationToken ct = default
        )
        {
            Received.Add(request.RequestType);
            return Task.FromResult(Result.Success(new ObsResponse(true, null, null)));
        }

        public Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
            Guid broadcasterId,
            Guid commandId,
            ObsRequestBatch batch,
            CancellationToken ct = default
        )
        {
            Received.AddRange(batch.Requests.Select(request => request.RequestType));
            IReadOnlyList<ObsResponse> responses =
            [
                .. batch.Requests.Select(_ => new ObsResponse(true, null, null)),
            ];
            return Task.FromResult(Result.Success(responses));
        }
    }

    private static ObsControlService Build(RecordingObs obs, bool mayBroadcast)
    {
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(Helper, Channel, BroadcastRight, Arg.Any<CancellationToken>())
            .Returns(Result.Success(mayBroadcast));
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(authorization)
            .BuildServiceProvider();
        return new(
            new BroadcastGuardedObsTransport(
                obs,
                new(Sanctions, provider.GetRequiredService<IServiceScopeFactory>())
            )
        );
    }

    private static OutboundSanction HelperAction() =>
        OutboundSanction.UserAction("obs:control", Helper);

    [Theory]
    [InlineData("OBSBasic.StartStreaming")]
    [InlineData("OBSBasic.StopStreaming")]
    [InlineData("OBSBasic.ForceStopStreaming")]
    [InlineData("OBSBasic.StartRecording")]
    [InlineData("OBSBasic.StopRecording")]
    [InlineData("OBSBasic.PauseRecording")]
    [InlineData("OBSBasic.UnpauseRecording")]
    [InlineData("OBSBasic.SplitFile")]
    [InlineData("SomePlugin.ToggleStreamAndChat")]
    [InlineData("some_plugin.record_vertical")]
    public async Task A_stream_or_record_hotkey_without_the_right_is_refused_and_never_reaches_obs(
        string hotkey
    )
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result result = await service.TriggerHotkeyAsync(Channel, hotkey);

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("broadcast control permission");
        obs.Received.Should().BeEmpty();
    }

    [Theory]
    [InlineData("OBSBasic.StartReplayBuffer")]
    [InlineData("OBSBasic.StopVirtualCam")]
    [InlineData("OBSBasic.EnablePreview")]
    [InlineData("OBSBasic.SelectScene")]
    [InlineData("libobs.show_scene_item.Starting stream")]
    [InlineData("SomePlugin.Confetti")]
    public async Task Any_other_hotkey_needs_no_broadcast_right(string hotkey)
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result result = await service.TriggerHotkeyAsync(Channel, hotkey);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        obs.Received.Should().Equal("TriggerHotkeyByName");
    }

    [Theory]
    [InlineData("StartStream")]
    [InlineData("StopStream")]
    [InlineData("ToggleStream")]
    [InlineData("StartRecord")]
    [InlineData("StopRecord")]
    [InlineData("ToggleRecord")]
    [InlineData("PauseRecord")]
    [InlineData("ResumeRecord")]
    [InlineData("ToggleRecordPause")]
    [InlineData("SplitRecordFile")]
    [InlineData("StartOutput")]
    [InlineData("StopOutput")]
    [InlineData("ToggleOutput")]
    [InlineData("CallVendorRequest")]
    [InlineData("TriggerHotkeyByKeySequence")]
    [InlineData("TriggerHotkeyByName")]
    public async Task A_raw_request_that_can_end_the_stream_is_refused_without_the_right(
        string requestType
    )
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result<ObsResponse> result = await service.RequestAsync(
            Channel,
            new(requestType, RequestData: null)
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        obs.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task One_stream_request_in_a_batch_refuses_the_whole_batch()
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result<IReadOnlyList<ObsResponse>> result = await service.RequestBatchAsync(
            Channel,
            new([
                new("SetCurrentProgramScene", RequestData: null),
                new("StopStream", RequestData: null),
            ])
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        obs.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task A_person_with_the_right_reaches_obs()
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: true);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result result = await service.TriggerHotkeyAsync(Channel, "OBSBasic.StopStreaming");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        obs.Received.Should().Equal("TriggerHotkeyByName");
    }

    [Fact]
    public async Task A_person_the_system_cannot_name_is_refused()
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: true);

        using IDisposable acting = Sanctions.Begin(
            OutboundSanction.UserAction("obs:control", actorUserId: null)
        );
        Result result = await service.SetStreamingAsync(Channel, ObsToggle.Stop);

        result.ErrorCode.Should().Be("FORBIDDEN");
        obs.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task The_streamers_own_pipeline_still_stops_the_stream()
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable configured = Sanctions.Begin(
            OutboundSanction.ChannelConfiguration("pipeline:end-stream")
        );
        Result stopped = await service.SetStreamingAsync(Channel, ObsToggle.Stop);
        Result pressed = await service.TriggerHotkeyAsync(Channel, "OBSBasic.StopRecording");

        stopped.IsSuccess.Should().BeTrue(stopped.ErrorMessage);
        pressed.IsSuccess.Should().BeTrue(pressed.ErrorMessage);
        obs.Received.Should().Equal("StopStream", "TriggerHotkeyByName");
    }

    [Fact]
    public async Task A_configured_run_that_a_person_started_answers_to_that_person()
    {
        RecordingObs obs = new();
        ObsControlService service = Build(obs, mayBroadcast: false);

        using IDisposable configured = Sanctions.Begin(
            OutboundSanction.ChannelConfiguration("automation:pipeline:x") with
            {
                ActorUserId = Helper,
            }
        );
        Result result = await service.SetRecordingAsync(Channel, RecordAction.Stop);

        result.ErrorCode.Should().Be("FORBIDDEN");
        obs.Received.Should().BeEmpty();
    }

    [Fact]
    public void The_running_bot_sends_every_obs_request_through_the_guard()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=obs_guard_test;Username=test;Password=test",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        provider
            .GetRequiredService<IObsTransport>()
            .Should()
            .BeOfType<BroadcastGuardedObsTransport>();
        services
            .Where(service => service.ServiceType == typeof(IPipelineService))
            .Should()
            .ContainSingle("a second registration would let a save go around the guard");
        using IServiceScope scope = provider.CreateScope();
        scope
            .ServiceProvider.GetRequiredService<IPipelineService>()
            .Should()
            .BeOfType<BroadcastGuardedPipelineService>();
    }
}
