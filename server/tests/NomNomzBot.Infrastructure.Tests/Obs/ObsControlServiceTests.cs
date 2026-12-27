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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the D7 request-building nuances (obs-control.md §3.1/§5): source visibility resolves the
/// numeric scene-item id FIRST and then enables with exactly that id; volume enforces dB XOR
/// multiplier; media verbs map to the OBS wire constants; and the pipeline actions parse their
/// config (variables included) into the same typed calls — a failed action writes
/// <c>obs.last_error</c> and fails closed.
/// </summary>
public sealed class ObsControlServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f801");

    private sealed class Harness
    {
        public required ObsControlService Service { get; init; }
        public required IObsTransport Transport { get; init; }
        public required List<ObsRequest> Requests { get; init; }
    }

    private static Harness Build(Func<ObsRequest, ObsResponse>? responder = null)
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
            .Returns(ci =>
            {
                ObsRequest request = ci.ArgAt<ObsRequest>(2);
                lock (requests)
                    requests.Add(request);
                ObsResponse response =
                    responder?.Invoke(request) ?? new ObsResponse(true, null, null);
                return Task.FromResult(Result.Success(response));
            });
        // A batch responder mirrors the single-request one, one ObsResponse per contained request, in order.
        transport
            .SendBatchAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ObsRequestBatch>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                ObsRequestBatch batch = ci.ArgAt<ObsRequestBatch>(2);
                List<ObsResponse> responses = [];
                foreach (ObsRequest request in batch.Requests)
                {
                    lock (requests)
                        requests.Add(request);
                    responses.Add(responder?.Invoke(request) ?? new ObsResponse(true, null, null));
                }
                return Task.FromResult(Result.Success<IReadOnlyList<ObsResponse>>(responses));
            });
        return new()
        {
            Service = new(transport),
            Transport = transport,
            Requests = requests,
        };
    }

    [Fact]
    public async Task State_carries_the_stream_and_record_timecodes_of_their_own_outputs()
    {
        Harness harness = Build(request =>
            request.RequestType switch
            {
                "GetStreamStatus" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["outputActive"] = true,
                        ["outputTimecode"] = "01:02:03.456",
                    },
                    null
                ),
                "GetRecordStatus" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["outputActive"] = true,
                        ["outputPaused"] = false,
                        ["outputTimecode"] = "00:00:09.000",
                    },
                    null
                ),
                _ => new(true, null, null),
            }
        );

        Result<ObsStateDto> state = await harness.Service.GetStateAsync(Channel);

        state.IsSuccess.Should().BeTrue();
        state.Value.StreamTimecode.Should().Be("01:02:03.456");
        state.Value.RecordTimecode.Should().Be("00:00:09.000");
        state.Value.Streaming.Should().BeTrue();
    }

    [Theory]
    [InlineData("GetStreamStatus")]
    [InlineData("GetRecordStatus")]
    public async Task A_failed_stream_or_record_read_is_an_error_never_off_air(string failing)
    {
        Harness harness = Build(request =>
            (request.RequestType == failing) switch
            {
                true => new(false, null, "OBS said no."),
                false => new(
                    true,
                    new Dictionary<string, object?> { ["outputActive"] = true },
                    null
                ),
            }
        );

        Result<ObsStateDto> state = await harness.Service.GetStateAsync(Channel);

        state.IsFailure.Should().BeTrue();
        state.ErrorCode.Should().Be("OBS_STATE_UNREADABLE");
    }

    [Fact]
    public async Task Source_visibility_resolves_the_item_id_first_then_enables_with_it()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneItemId") switch
            {
                true => new(true, new Dictionary<string, object?> { ["sceneItemId"] = 42d }, null),
                false => new ObsResponse(true, null, null),
            }
        );

        Result result = await h.Service.SetSourceVisibleAsync(
            Channel,
            "Live",
            "Cam",
            visible: false
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        h.Requests.Select(r => r.RequestType)
            .Should()
            .ContainInOrder("GetSceneItemId", "SetSceneItemEnabled");
        ObsRequest enable = h.Requests.Single(r => r.RequestType == "SetSceneItemEnabled");
        enable.RequestData!["sceneItemId"].Should().Be(42);
        enable.RequestData!["sceneItemEnabled"].Should().Be(false);
    }

    [Fact]
    public async Task Set_scene_item_enabled_sends_the_item_id_directly_without_a_lookup()
    {
        Harness h = Build();

        Result result = await h.Service.SetSceneItemEnabledAsync(Channel, "Live", 42, true);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ObsRequest sent = h.Requests.Single();
        sent.RequestType.Should().Be("SetSceneItemEnabled");
        sent.RequestData!["sceneName"].Should().Be("Live");
        sent.RequestData!["sceneItemId"].Should().Be(42);
        sent.RequestData!["sceneItemEnabled"].Should().Be(true);
    }

    [Fact]
    public async Task Set_scene_item_locked_sends_the_lock_flag_for_the_item()
    {
        Harness h = Build();

        Result result = await h.Service.SetSceneItemLockedAsync(Channel, "Live", 42, true);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ObsRequest sent = h.Requests.Single();
        sent.RequestType.Should().Be("SetSceneItemLocked");
        sent.RequestData!["sceneName"].Should().Be("Live");
        sent.RequestData!["sceneItemId"].Should().Be(42);
        sent.RequestData!["sceneItemLocked"].Should().Be(true);
    }

    [Fact]
    public async Task Get_scene_item_list_parses_the_locked_flag_per_item()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneItemList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["sceneItems"] =
                            """[{"sceneItemId":1,"sourceName":"Webcam","sceneItemEnabled":true,"sceneItemLocked":true},{"sceneItemId":2,"sourceName":"Overlay","sceneItemEnabled":true}]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsSceneItemDto>> result = await h.Service.GetSceneItemListAsync(
            Channel,
            "Live"
        );

        result.Value.Single(i => i.SourceName == "Webcam").Locked.Should().BeTrue();
        result.Value.Single(i => i.SourceName == "Overlay").Locked.Should().BeFalse();
    }

    [Fact]
    public async Task Volume_takes_db_xor_multiplier()
    {
        Harness h = Build();

        Result both = await h.Service.SetInputVolumeAsync(Channel, "Mic", -6.0, 0.5);
        both.IsFailure.Should().BeTrue("dB and multiplier together is ambiguous");
        both.ErrorCode.Should().Be("VALIDATION_FAILED");

        Result neither = await h.Service.SetInputVolumeAsync(Channel, "Mic", null, null);
        neither.IsFailure.Should().BeTrue();

        Result db = await h.Service.SetInputVolumeAsync(Channel, "Mic", -6.0, null);
        db.IsSuccess.Should().BeTrue(db.ErrorMessage);
        ObsRequest sent = h.Requests.Single();
        sent.RequestData!.Should().ContainKey("inputVolumeDb");
        sent.RequestData!.Should().NotContainKey("inputVolumeMul");
    }

    [Theory]
    [InlineData(120, -20, 100)]
    [InlineData(19_990, 50, 20_000)]
    [InlineData(-900, -100, -950)]
    public async Task Moving_a_delay_starts_from_the_delay_obs_has_and_stops_at_its_limits(
        int currentMs,
        int changeMs,
        int expectedMs
    )
    {
        Harness h = Build(request =>
            request.RequestType switch
            {
                "GetInputAudioSyncOffset" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["inputAudioSyncOffset"] = (double)currentMs,
                    },
                    null
                ),
                _ => new(true, null, null),
            }
        );

        Result<int> moved = await h.Service.ShiftInputSyncOffsetAsync(Channel, "Mic", changeMs);

        moved.Value.Should().Be(expectedMs);
        ObsRequest written = h.Requests.Single(r => r.RequestType == "SetInputAudioSyncOffset");
        written.RequestData!["inputName"].Should().Be("Mic");
        written.RequestData!["inputAudioSyncOffset"].Should().Be(expectedMs);
    }

    [Fact]
    public async Task Media_verbs_map_to_the_obs_wire_constants()
    {
        Harness h = Build();

        await h.Service.TriggerMediaAsync(Channel, "Video", MediaAction.Restart);

        h.Requests.Single()
            .RequestData!["mediaAction"]
            .Should()
            .Be("OBS_WEBSOCKET_MEDIA_INPUT_ACTION_RESTART");
    }

    [Fact]
    public async Task The_set_source_action_parses_config_and_fails_closed()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneItemId") switch
            {
                true => new(true, new Dictionary<string, object?> { ["sceneItemId"] = 7d }, null),
                false => new ObsResponse(true, null, null),
            }
        );
        ObsSetSourceAction action = new(h.Service);
        PipelineExecutionContext ctx = NewContext();
        ctx.Variables["target_scene"] = "Live";

        // Variable-resolved scene + explicit source + visible=false.
        ActionResult ok = await action.ExecuteAsync(
            ctx,
            Definition(
                """{ "type": "obs_set_source", "scene": "{target_scene}", "source": "Cam", "visible": false }"""
            )
        );
        ok.Succeeded.Should().BeTrue(ok.ErrorMessage);
        h.Requests.Single(r => r.RequestType == "GetSceneItemId")
            .RequestData!["sceneName"]
            .Should()
            .Be("Live");

        // Missing config fails without touching OBS.
        int requestsBefore = h.Requests.Count;
        ActionResult missing = await action.ExecuteAsync(
            NewContext(),
            Definition("""{ "type": "obs_set_source", "source": "Cam" }""")
        );
        missing.Succeeded.Should().BeFalse();
        h.Requests.Count.Should().Be(requestsBefore, "a rejected action never reaches OBS");
    }

    [Fact]
    public async Task Switch_scene_succeeds_whether_or_not_the_target_is_already_active()
    {
        // Models real obs-websocket behavior: SetCurrentProgramScene is a plain "set" request — it
        // validates the scene exists, then applies it (obs_frontend_set_current_scene). OBS never
        // compares against the scene that's already active, so requesting the CURRENT scene answers
        // requestStatus.result = true exactly like requesting any other valid scene — it's a genuine
        // no-op at the protocol level, not something this codebase needs to special-case.
        string currentScene = "Starting Soon";
        Harness h = Build(request =>
        {
            if (request.RequestType == "SetCurrentProgramScene")
            {
                currentScene = (string)request.RequestData!["sceneName"]!;
                return new ObsResponse(true, null, null);
            }
            return (request.RequestType == "GetCurrentProgramScene") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?> { ["currentProgramSceneName"] = currentScene },
                    null
                ),
                false => new ObsResponse(true, null, null),
            };
        });
        ObsSwitchSceneAction action = new(h.Service);
        PipelineExecutionContext ctx = NewContext();

        // Regression: switching to a DIFFERENT scene still succeeds.
        ActionResult toDifferent = await action.ExecuteAsync(
            ctx,
            Definition("""{ "type": "obs_switch_scene", "scene": "Live" }""")
        );
        toDifferent.Succeeded.Should().BeTrue(toDifferent.ErrorMessage);
        currentScene.Should().Be("Live");

        // The go-live pipeline needs to land on "Starting Soon" and be forgiving if it's already
        // there — switching to the scene that's ALREADY active must also succeed, not surface as a
        // pipeline-execution error.
        ActionResult toAlreadyActive = await action.ExecuteAsync(
            ctx,
            Definition("""{ "type": "obs_switch_scene", "scene": "Live" }""")
        );
        toAlreadyActive.Succeeded.Should().BeTrue(toAlreadyActive.ErrorMessage);
        ctx.Variables.Should().NotContainKey("obs.last_error");
        h.Requests.Count(r => r.RequestType == "SetCurrentProgramScene").Should().Be(2);
    }

    [Fact]
    public async Task A_failed_obs_call_lands_in_obs_last_error()
    {
        Harness h = Build(_ => new(false, null, "output already active"));
        ObsRecordingAction action = new(h.Service);
        PipelineExecutionContext ctx = NewContext();

        ActionResult result = await action.ExecuteAsync(
            ctx,
            Definition("""{ "type": "obs_recording", "action": "start" }""")
        );

        result.Succeeded.Should().BeFalse();
        ctx.Variables["obs.last_error"].Should().Be("output already active");
        h.Requests.Single().RequestType.Should().Be("StartRecord");
    }

    [Fact]
    public async Task Get_inputs_enriches_audio_inputs_with_live_mute_and_volume()
    {
        // GetInputList returns two inputs; the mixer needs each one's real mute + volume so its sliders open on
        // truth. An audio input answers GetInputMute/GetInputVolume; a non-audio input (image) rejects them and
        // must come back with null mute/volume so the mixer can tell them apart.
        Harness h = Build(request =>
            request.RequestType switch
            {
                "GetInputList" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["inputs"] =
                            """[{"inputName":"Mic","inputKind":"wasapi_input_capture"},{"inputName":"Logo","inputKind":"image_source"}]""",
                    },
                    null
                ),
                "GetInputMute" when Name(request) == "Mic" => new(
                    true,
                    new Dictionary<string, object?> { ["inputMuted"] = true },
                    null
                ),
                "GetInputVolume" when Name(request) == "Mic" => new(
                    true,
                    new Dictionary<string, object?> { ["inputVolumeDb"] = -12.5d },
                    null
                ),
                // The image source has no audio — OBS rejects these two calls.
                "GetInputMute" or "GetInputVolume" => new(false, null, "input has no audio"),
                _ => new(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsInputDto>> result = await h.Service.GetInputsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().HaveCount(2);

        ObsInputDto mic = result.Value.Single(i => i.Name == "Mic");
        mic.Muted.Should().BeTrue();
        mic.VolumeDb.Should().Be(-12.5d);

        ObsInputDto logo = result.Value.Single(i => i.Name == "Logo");
        logo.Muted.Should().BeNull("a non-audio input exposes no mixer state");
        logo.VolumeDb.Should().BeNull();
    }

    [Fact]
    public async Task Get_scene_item_list_parses_id_name_and_enabled_state_per_item()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneItemList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["sceneItems"] =
                            """[{"sceneItemId":1,"sourceName":"Webcam","sceneItemEnabled":true},{"sceneItemId":2,"sourceName":"Chat Overlay","sceneItemEnabled":false}]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsSceneItemDto>> result = await h.Service.GetSceneItemListAsync(
            Channel,
            "Live"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        h.Requests.Single().RequestData!["sceneName"].Should().Be("Live");
        result.Value.Should().HaveCount(2);
        ObsSceneItemDto webcam = result.Value.Single(i => i.SourceName == "Webcam");
        webcam.SceneItemId.Should().Be(1);
        webcam.Enabled.Should().BeTrue();
        ObsSceneItemDto overlay = result.Value.Single(i => i.SourceName == "Chat Overlay");
        overlay.SceneItemId.Should().Be(2);
        overlay.Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task Get_scene_item_list_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "scene not found"));

        Result<IReadOnlyList<ObsSceneItemDto>> result = await h.Service.GetSceneItemListAsync(
            Channel,
            "Missing"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("scene not found");
    }

    [Fact]
    public async Task Get_virtual_cam_status_returns_the_real_output_active_flag()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetVirtualCamStatus") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?> { ["outputActive"] = true },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<ObsVirtualCamStatusDto> result = await h.Service.GetVirtualCamStatusAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.OutputActive.Should().BeTrue();
    }

    [Fact]
    public async Task Get_virtual_cam_status_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "virtual cam not available"));

        Result<ObsVirtualCamStatusDto> result = await h.Service.GetVirtualCamStatusAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("virtual cam not available");
    }

    [Fact]
    public async Task Get_stats_parses_cpu_memory_fps_and_frame_counters()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetStats") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["cpuUsage"] = 12.5d,
                        ["memoryUsage"] = 512.25d,
                        ["activeFps"] = 59.94d,
                        ["renderTotalFrames"] = 10000d,
                        ["renderSkippedFrames"] = 3d,
                        ["outputTotalFrames"] = 9998d,
                        ["outputSkippedFrames"] = 1d,
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<ObsStatsDto> result = await h.Service.GetStatsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().Be(new ObsStatsDto(12.5, 512.25, 59.94, 10000, 3, 9998, 1));
    }

    [Fact]
    public async Task Get_stats_adds_the_stream_and_record_status_and_the_target_fps()
    {
        Harness h = Build(request =>
            request.RequestType switch
            {
                "GetStats" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["cpuUsage"] = 1.5d,
                        ["memoryUsage"] = 512d,
                        ["activeFps"] = 30d,
                        ["renderTotalFrames"] = 200000d,
                        ["renderSkippedFrames"] = 57d,
                        ["outputTotalFrames"] = 200000d,
                        ["outputSkippedFrames"] = 55d,
                    },
                    null
                ),
                "GetStreamStatus" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["outputActive"] = true,
                        ["outputReconnecting"] = false,
                        ["outputTimecode"] = "01:55:40.123",
                        ["outputCongestion"] = 0.25d,
                        ["outputBytes"] = 7_000_000_000d,
                        ["outputSkippedFrames"] = 0d,
                        ["outputTotalFrames"] = 207_000d,
                    },
                    null
                ),
                "GetRecordStatus" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["outputActive"] = true,
                        ["outputPaused"] = false,
                        ["outputTimecode"] = "01:55:40.456",
                        ["outputBytes"] = 9_000_000_000d,
                    },
                    null
                ),
                "GetVideoSettings" => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["fpsNumerator"] = 30d,
                        ["fpsDenominator"] = 1d,
                    },
                    null
                ),
                _ => new ObsResponse(true, null, null),
            }
        );

        Result<ObsStatsDto> result = await h.Service.GetStatsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ObsStatsDto stats = result.Value;
        stats.OutputSkippedFrames.Should().Be(55);
        stats.StreamActive.Should().BeTrue();
        stats.StreamSkippedFrames.Should().Be(0);
        stats.StreamTotalFrames.Should().Be(207_000);
        stats.StreamBytes.Should().Be(7_000_000_000L);
        stats.StreamCongestion.Should().Be(0.25);
        stats.StreamTimecode.Should().Be("01:55:40.123");
        stats.RecordActive.Should().BeTrue();
        stats.RecordPaused.Should().BeFalse();
        stats.RecordBytes.Should().Be(9_000_000_000L);
        stats.RecordTimecode.Should().Be("01:55:40.456");
        stats.TargetFps.Should().Be(30);
    }

    [Fact]
    public async Task Get_stats_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "obs not ready"));

        Result<ObsStatsDto> result = await h.Service.GetStatsAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("obs not ready");
    }

    [Fact]
    public async Task Get_scene_transition_list_parses_name_and_flags_the_current_one()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneTransitionList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["currentSceneTransitionName"] = "Fade",
                        ["transitions"] =
                            """[{"transitionName":"Fade","transitionKind":"fade_transition","transitionFixed":false,"transitionConfigurable":true,"transitionKindEnabled":true},{"transitionName":"Cut","transitionKind":"cut_transition","transitionFixed":true,"transitionConfigurable":false,"transitionKindEnabled":true}]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsTransitionDto>> result =
            await h.Service.GetSceneTransitionListAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().HaveCount(2);
        ObsTransitionDto fade = result.Value.Single(t => t.Name == "Fade");
        fade.IsCurrent.Should().BeTrue();
        ObsTransitionDto cut = result.Value.Single(t => t.Name == "Cut");
        cut.IsCurrent.Should().BeFalse();
    }

    [Fact]
    public async Task Get_scene_transition_list_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "not connected"));

        Result<IReadOnlyList<ObsTransitionDto>> result =
            await h.Service.GetSceneTransitionListAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("not connected");
    }

    [Fact]
    public async Task Get_source_filter_list_forwards_the_source_name_and_parses_each_filter()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSourceFilterList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["filters"] =
                            """[{"filterEnabled":true,"filterIndex":0,"filterKind":"chroma_key_filter_v2","filterName":"Chroma Key","filterSettings":{}},{"filterEnabled":false,"filterIndex":1,"filterKind":"color_filter_v2","filterName":"Color Correction","filterSettings":{}}]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsFilterDto>> result = await h.Service.GetSourceFilterListAsync(
            Channel,
            "Webcam"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        h.Requests.Single().RequestData!["sourceName"].Should().Be("Webcam");
        result.Value.Should().HaveCount(2);
        ObsFilterDto chroma = result.Value.Single(f => f.Name == "Chroma Key");
        chroma.Kind.Should().Be("chroma_key_filter_v2");
        chroma.Enabled.Should().BeTrue();
        chroma.Index.Should().Be(0);
        ObsFilterDto color = result.Value.Single(f => f.Name == "Color Correction");
        color.Enabled.Should().BeFalse();
        color.Index.Should().Be(1);
    }

    [Fact]
    public async Task Get_source_filter_list_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "source not found"));

        Result<IReadOnlyList<ObsFilterDto>> result = await h.Service.GetSourceFilterListAsync(
            Channel,
            "Missing"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("source not found");
    }

    [Fact]
    public async Task Get_hotkey_list_parses_every_hotkey_name()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetHotkeyList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["hotkeys"] =
                            """["OBSBasic.StartStreaming","OBSBasic.StopStreaming","ReplayBuffer.Save"]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<string>> result = await h.Service.GetHotkeyListAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Should()
            .BeEquivalentTo([
                "OBSBasic.StartStreaming",
                "OBSBasic.StopStreaming",
                "ReplayBuffer.Save",
            ]);
    }

    [Fact]
    public async Task Get_hotkey_list_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "not connected"));

        Result<IReadOnlyList<string>> result = await h.Service.GetHotkeyListAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("not connected");
    }

    [Fact]
    public async Task Get_studio_mode_enabled_returns_the_real_studio_mode_flag()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetStudioModeEnabled") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?> { ["studioModeEnabled"] = true },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<ObsStudioModeStatusDto> result = await h.Service.GetStudioModeEnabledAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task Get_studio_mode_enabled_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "not connected"));

        Result<ObsStudioModeStatusDto> result = await h.Service.GetStudioModeEnabledAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("not connected");
    }

    private static ObsResponse SourceStreamAnswer(
        ObsRequest request,
        bool active,
        bool showing,
        bool studioMode
    ) =>
        request.RequestType switch
        {
            "GetSourceActive" => new(
                true,
                new Dictionary<string, object?>
                {
                    ["videoActive"] = active,
                    ["videoShowing"] = showing,
                },
                null
            ),
            "GetStudioModeEnabled" => new(
                true,
                new Dictionary<string, object?> { ["studioModeEnabled"] = studioMode },
                null
            ),
            _ => new ObsResponse(true, null, null),
        };

    [Fact]
    public async Task Source_on_stream_when_obs_reports_it_active_in_program()
    {
        Harness h = Build(r =>
            SourceStreamAnswer(r, active: true, showing: true, studioMode: true)
        );

        Result<ObsSourceStreamState> result = await h.Service.IsSourceOnStreamAsync(Channel, "Src");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().Be(ObsSourceStreamState.OnStream);
        h.Requests.Select(r => r.RequestType).Should().Equal("GetSourceActive");
        h.Requests[0].RequestData!["sourceName"].Should().Be("Src");
    }

    [Fact]
    public async Task Source_in_studio_mode_preview_only_is_reported_as_needing_the_transition()
    {
        Harness h = Build(r =>
            SourceStreamAnswer(r, active: false, showing: true, studioMode: true)
        );

        Result<ObsSourceStreamState> result = await h.Service.IsSourceOnStreamAsync(Channel, "Src");

        result.Value.Should().Be(ObsSourceStreamState.PreviewOnly);
    }

    [Fact]
    public async Task Source_not_showing_anywhere_means_its_scene_is_not_live()
    {
        Harness h = Build(r =>
            SourceStreamAnswer(r, active: false, showing: false, studioMode: true)
        );
        (await h.Service.IsSourceOnStreamAsync(Channel, "Src"))
            .Value.Should()
            .Be(ObsSourceStreamState.SceneNotLive);

        Harness noStudio = Build(r =>
            SourceStreamAnswer(r, active: false, showing: true, studioMode: false)
        );
        (await noStudio.Service.IsSourceOnStreamAsync(Channel, "Src"))
            .Value.Should()
            .Be(ObsSourceStreamState.SceneNotLive);
    }

    [Fact]
    public async Task Source_on_stream_check_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "not connected"));

        Result<ObsSourceStreamState> result = await h.Service.IsSourceOnStreamAsync(Channel, "Src");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Set_studio_mode_enabled_sends_the_studio_mode_enabled_flag()
    {
        Harness h = Build();

        Result on = await h.Service.SetStudioModeEnabledAsync(Channel, true);
        on.IsSuccess.Should().BeTrue(on.ErrorMessage);
        h.Requests.Single().RequestType.Should().Be("SetStudioModeEnabled");
        h.Requests.Single().RequestData!["studioModeEnabled"].Should().Be(true);

        h.Requests.Clear();
        Result off = await h.Service.SetStudioModeEnabledAsync(Channel, false);
        off.IsSuccess.Should().BeTrue(off.ErrorMessage);
        h.Requests.Single().RequestData!["studioModeEnabled"].Should().Be(false);
    }

    [Fact]
    public async Task Set_studio_mode_enabled_surfaces_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "studio mode not available"));

        Result result = await h.Service.SetStudioModeEnabledAsync(Channel, true);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("studio mode not available");
    }

    [Fact]
    public async Task Get_scene_collections_parses_the_names_and_flags_the_current_one()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetSceneCollectionList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["currentSceneCollectionName"] = "Gaming",
                        ["sceneCollections"] = """["Chatting","Gaming"]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsSceneCollectionDto>> result =
            await h.Service.GetSceneCollectionsAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.Should()
            .Equal(new ObsSceneCollectionDto("Chatting", false), new("Gaming", true));
    }

    [Fact]
    public async Task Set_scene_collection_sends_the_collection_name_to_obs()
    {
        Harness h = Build();

        Result result = await h.Service.SetSceneCollectionAsync(Channel, "Gaming");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        h.Requests.Single().RequestType.Should().Be("SetCurrentSceneCollection");
        h.Requests.Single().RequestData!["sceneCollectionName"].Should().Be("Gaming");
    }

    [Fact]
    public async Task Get_profiles_parses_the_names_and_flags_the_current_one()
    {
        Harness h = Build(request =>
            (request.RequestType == "GetProfileList") switch
            {
                true => new(
                    true,
                    new Dictionary<string, object?>
                    {
                        ["currentProfileName"] = "Untitled",
                        ["profiles"] = """["Untitled","Low bitrate"]""",
                    },
                    null
                ),
                false => new ObsResponse(true, null, null),
            }
        );

        Result<IReadOnlyList<ObsProfileDto>> result = await h.Service.GetProfilesAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().Equal(new ObsProfileDto("Untitled", true), new("Low bitrate", false));
    }

    [Fact]
    public async Task Set_profile_sends_the_profile_name_to_obs()
    {
        Harness h = Build();

        Result result = await h.Service.SetProfileAsync(Channel, "Low bitrate");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        h.Requests.Single().RequestType.Should().Be("SetCurrentProfile");
        h.Requests.Single().RequestData!["profileName"].Should().Be("Low bitrate");
    }

    [Fact]
    public async Task Get_scene_collections_and_profiles_surface_an_obs_error_as_a_failure()
    {
        Harness h = Build(_ => new(false, null, "not connected"));

        Result<IReadOnlyList<ObsSceneCollectionDto>> collections =
            await h.Service.GetSceneCollectionsAsync(Channel);
        Result<IReadOnlyList<ObsProfileDto>> profiles = await h.Service.GetProfilesAsync(Channel);

        collections.IsFailure.Should().BeTrue();
        collections.ErrorMessage.Should().Be("not connected");
        profiles.IsFailure.Should().BeTrue();
        profiles.ErrorMessage.Should().Be("not connected");
    }

    private static string? Name(ObsRequest request) =>
        request.RequestData?.GetValueOrDefault("inputName") as string;

    private static PipelineExecutionContext NewContext() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "u",
            TriggeredByDisplayName = "U",
            MessageId = "",
            RawMessage = "",
        };

    private static ActionDefinition Definition(string json) =>
        System.Text.Json.JsonSerializer.Deserialize<ActionDefinition>(json)!;
}
