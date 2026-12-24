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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Infrastructure.Tests.Obs;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A saved pipeline runs from chat with no person behind it. A helper who may edit pipelines but may not start
/// or stop the stream can read, name and turn off a pipeline that does so; what it does stays the streamer's.
/// </summary>
public sealed class BroadcastGuardedPipelineServiceTests : IDisposable
{
    private const string EndStream = BroadcastGuardRig.EndStream;
    private const string Hello = BroadcastGuardRig.Hello;
    private const string Bye = """{"type":"send_message","message":"bye"}""";

    private static readonly string Channel = BroadcastGuardRig.Channel.ToString();

    private readonly BroadcastGuardRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private static JsonElement Graph(params string[] actions) =>
        GraphWhen(condition: null, actions);

    private static JsonElement GraphWhen(object? condition, params string[] actions)
    {
        object[] steps =
        [
            .. actions.Select(action => new
            {
                action = JsonSerializer.Deserialize<JsonElement>(action),
                condition,
            }),
        ];
        return JsonSerializer.SerializeToElement(new { steps });
    }

    private static CreatePipelineDto NewPipeline(params string[] actions) =>
        new()
        {
            Name = "end",
            TriggerKind = "command",
            GraphJsonCache = Graph(actions),
        };

    private static Func<IServiceProvider, Task<Result<PipelineDto>>> Create(
        CreatePipelineDto request
    ) => services => services.GetRequiredService<IPipelineService>().CreateAsync(Channel, request);

    private Task<Result<PipelineDto>> HelperUpdatesAsync(Guid id, UpdatePipelineDto request) =>
        _rig.RunAsHelperAsync(services =>
            services.GetRequiredService<IPipelineService>().UpdateAsync(Channel, id, request)
        );

    /// <summary>Saved with no person behind it, before the helper comes along.</summary>
    private async Task<Guid> SavedByStreamerAsync(params string[] actions)
    {
        Result<PipelineDto> saved = await _rig.RunAsync(Create(NewPipeline(actions)));
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        return saved.Value.Id;
    }

    /// <summary>The pipeline and its steps as they are stored, to see that a refusal changed nothing.</summary>
    private List<string> Stored() =>
        [.. _rig.Rows(typeof(PipelineEntity)), .. _rig.Rows(typeof(PipelineStep))];

    private async Task ShouldBeRefusedAsync(Guid id, UpdatePipelineDto request)
    {
        List<string> before = Stored();

        Result<PipelineDto> refused = await HelperUpdatesAsync(id, request);

        refused.ErrorCode.Should().Be("FORBIDDEN");
        refused.ErrorMessage.Should().Contain("obs:control:broadcast");
        Stored().Should().Equal(before);

        _rig.MayBroadcast = true;
        Result<PipelineDto> saved = await HelperUpdatesAsync(id, request);
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
    }

    [Theory]
    [InlineData(EndStream)]
    [InlineData("""{"type":"OBS_Streaming","action":"stop"}""")]
    [InlineData("""{"type":"obs_recording","action":"stop"}""")]
    [InlineData("""{"type":"obs_call_vendor","vendor":"x","request_type":"y"}""")]
    [InlineData("""{"type":"obs_hotkey","hotkey_name":"OBSBasic.StopStreaming"}""")]
    [InlineData("""{"type":"obs_hotkey","hotkey_name":"{args}"}""")]
    [InlineData("""{"type":"obs_request","request_type":"StopStream"}""")]
    [InlineData("""{"type":"obs_request","request_type":"{args}"}""")]
    [InlineData(
        """{"type":"obs_request","request_type":"TriggerHotkeyByName","request_data":{"hotkeyName":"OBSBasic.StopRecording"}}"""
    )]
    [InlineData(
        """{"type":"obs_request_batch","requests":[{"request_type":"GetVersion"},{"request_type":"StopStream"}]}"""
    )]
    public async Task A_helper_without_the_right_cannot_save_a_step_that_ends_the_stream(
        string step
    )
    {
        Guid existing = await SavedByStreamerAsync(Hello);
        List<string> before = Stored();

        Result<PipelineDto> created = await _rig.RunAsHelperAsync(Create(NewPipeline(step)));
        Result<PipelineDto> updated = await HelperUpdatesAsync(
            existing,
            new() { GraphJsonCache = Graph(Hello, step) }
        );

        created.ErrorCode.Should().Be("FORBIDDEN");
        updated.ErrorCode.Should().Be("FORBIDDEN");
        updated.ErrorMessage.Should().Contain("obs:control:broadcast");
        Stored().Should().Equal(before);
    }

    [Theory]
    [InlineData("""{"type":"obs_hotkey","hotkey_name":"OBSBasic.Screenshot"}""")]
    [InlineData("""{"type":"obs_request","request_type":"SaveReplayBuffer"}""")]
    [InlineData("""{"type":"obs_request_batch","requests":[{"request_type":"GetVersion"}]}""")]
    public async Task A_helper_without_the_right_still_saves_other_obs_steps(string step)
    {
        Result<PipelineDto> created = await _rig.RunAsHelperAsync(Create(NewPipeline(step)));

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        _rig.Rows(typeof(PipelineStep)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_helper_cannot_lead_a_pipeline_to_one_that_ends_the_stream()
    {
        Guid end = await SavedByStreamerAsync(EndStream);
        Guid hello = await SavedByStreamerAsync(Hello);
        string runEnd = JsonSerializer.Serialize(new { type = "run_pipeline", pipeline = end });
        List<string> before = Stored();

        Result<PipelineDto> created = await _rig.RunAsHelperAsync(Create(NewPipeline(runEnd)));

        created.ErrorCode.Should().Be("FORBIDDEN");
        Stored().Should().Equal(before);
        await ShouldBeRefusedAsync(hello, new() { GraphJsonCache = Graph(Hello, runEnd) });
    }

    [Theory]
    [InlineData(Bye, EndStream)]
    [InlineData(EndStream, Hello)]
    [InlineData(Hello, """{"type":"obs_streaming","action":"toggle"}""")]
    [InlineData(EndStream, EndStream)]
    [InlineData(Hello, Bye)]
    public async Task A_helper_cannot_change_the_steps_around_the_streamers_own_step(
        string first,
        string second
    )
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);

        await ShouldBeRefusedAsync(id, new() { GraphJsonCache = Graph(first, second) });
    }

    [Fact]
    public async Task A_helper_cannot_change_when_the_streamers_own_step_runs()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);
        object everyone = new { type = "user_role", min_role = "everyone" };

        await ShouldBeRefusedAsync(
            id,
            new() { GraphJsonCache = GraphWhen(everyone, Hello, EndStream) }
        );
    }

    [Fact]
    public async Task A_helper_turns_the_pipeline_off_but_not_on_again()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);

        Result<PipelineDto> off = await HelperUpdatesAsync(id, new() { IsEnabled = false });

        off.IsSuccess.Should().BeTrue(off.ErrorMessage);
        off.Value.IsEnabled.Should().BeFalse();
        await ShouldBeRefusedAsync(id, new() { IsEnabled = true });
    }

    /// <summary>The editor sends the whole pipeline back, also when only its name is new.</summary>
    [Fact]
    public async Task A_helper_changes_the_name_and_the_description()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);
        Result<PipelineDto> opened = await _rig.RunAsHelperAsync(services =>
            services.GetRequiredService<IPipelineService>().GetAsync(Channel, id)
        );

        Result<PipelineDto> renamed = await HelperUpdatesAsync(
            id,
            new()
            {
                Name = "Closing time",
                Description = "Ends the stream",
                IsEnabled = true,
                TriggerKind = opened.Value.TriggerKind,
                GraphJsonCache = opened.Value.GraphJsonCache,
                Inputs = opened.Value.Inputs,
            }
        );

        renamed.IsSuccess.Should().BeTrue(renamed.ErrorMessage);
        renamed.Value.Name.Should().Be("Closing time");
        renamed.Value.Description.Should().Be("Ends the stream");
    }

    [Fact]
    public async Task A_helper_deletes_the_pipeline()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);
        List<string> before = Stored();

        Result deleted = await _rig.RunAsHelperAsync(services =>
            services.GetRequiredService<IPipelineService>().DeleteAsync(Channel, id)
        );

        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        Stored().Should().NotEqual(before);
    }

    /// <summary>A step that schedules by name would start running the renamed pipeline.</summary>
    [Fact]
    public async Task A_helper_cannot_give_it_the_name_that_another_step_schedules()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);
        _rig.AddPipeline("outer", """{"type":"schedule_pipeline","pipeline":"Goodbye"}""");

        await ShouldBeRefusedAsync(id, new() { Name = "goodbye" });
    }

    [Fact]
    public async Task A_pipeline_known_only_from_its_rows_is_guarded_too()
    {
        Guid id = _rig.AddPipeline("End stream", Hello, EndStream);

        await ShouldBeRefusedAsync(id, new() { GraphJsonCache = Graph(Bye, EndStream) });
    }

    [Fact]
    public async Task A_person_with_the_right_and_the_bot_itself_save_the_step()
    {
        Result<PipelineDto> byBot = await _rig.RunAsync(Create(NewPipeline(EndStream)));
        byBot.IsSuccess.Should().BeTrue(byBot.ErrorMessage);

        _rig.MayBroadcast = true;
        Result<PipelineDto> byPerson = await _rig.RunAsHelperAsync(Create(NewPipeline(EndStream)));

        byPerson.IsSuccess.Should().BeTrue(byPerson.ErrorMessage);
        _rig.Rows(typeof(PipelineStep)).Should().HaveCount(2);
    }
}
