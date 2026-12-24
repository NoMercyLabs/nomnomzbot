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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Pipeline;
using NSubstitute;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A saved pipeline runs from chat with no person behind it, so a helper who may edit pipelines but may not
/// start or stop the stream cannot save a new step that does. The streamer's own steps stay in place.
/// </summary>
public sealed class BroadcastGuardedPipelineServiceTests : IDisposable
{
    private const string EndStream = """{"type":"obs_streaming","action":"stop"}""";
    private const string Hello = """{"type":"send_message","message":"hello"}""";
    private const string Bye = """{"type":"send_message","message":"bye"}""";

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d120");
    private static readonly Guid Helper = Guid.Parse("0192a000-0000-7000-8000-00000000d121");
    private static readonly OutboundSanctionAccessor Sanctions = new();

    private readonly PipelineTestRunDbContext _db = PipelineTestRunDbContext.New();

    public void Dispose() => _db.Dispose();

    private sealed class FakeAction(string type) : ICommandAction
    {
        public string ActionType => type;
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        ) => Task.FromResult(ActionResult.Success());
    }

    private BroadcastGuardedPipelineService Build(bool mayBroadcast)
    {
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                Helper,
                Channel,
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(mayBroadcast));
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(authorization)
            .BuildServiceProvider();
        string[] types =
        [
            "send_message",
            "obs_streaming",
            "obs_recording",
            "obs_call_vendor",
            "obs_hotkey",
            "obs_request",
            "obs_request_batch",
        ];
        PipelineService service = new(
            _db,
            new PassThroughUnitOfWork(),
            Substitute.For<IEventBus>(),
            new CommandConfigValidator(
                [.. types.Select(type => new FakeAction(type))],
                new TemplateHelperValidator()
            ),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IOverlayPresenceRegistry>()
        );
        return new(service, new(Sanctions, provider.GetRequiredService<IServiceScopeFactory>()));
    }

    private static IDisposable AsHelper() =>
        Sanctions.Begin(OutboundSanction.UserAction("pipelines:write", Helper));

    private static JsonElement Graph(params string[] actions)
    {
        object[] steps =
        [
            .. actions.Select(action => new
            {
                action = JsonSerializer.Deserialize<JsonElement>(action),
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

    /// <summary>The streamer's own save, made before the helper comes along.</summary>
    private async Task<Guid> SavedByStreamerAsync(params string[] actions)
    {
        Result<PipelineDto> saved = await Build(mayBroadcast: true)
            .CreateAsync(Channel.ToString(), NewPipeline(actions));
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        return saved.Value.Id;
    }

    private async Task<List<string>> StoredStepsAsync(Guid id) =>
        await _db
            .PipelineSteps.AsNoTracking()
            .Where(step => step.PipelineId == id)
            .OrderBy(step => step.Order)
            .Select(step => step.ConfigJson)
            .ToListAsync();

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
        List<string> before = await StoredStepsAsync(existing);
        BroadcastGuardedPipelineService service = Build(mayBroadcast: false);

        using IDisposable acting = AsHelper();
        Result<PipelineDto> created = await service.CreateAsync(
            Channel.ToString(),
            NewPipeline(step)
        );
        Result<PipelineDto> updated = await service.UpdateAsync(
            Channel.ToString(),
            existing,
            new() { GraphJsonCache = Graph(Hello, step) }
        );

        created.ErrorCode.Should().Be("FORBIDDEN");
        updated.ErrorCode.Should().Be("FORBIDDEN");
        updated.ErrorMessage.Should().Contain("obs:control:broadcast");
        (await _db.Pipelines.CountAsync()).Should().Be(1);
        (await StoredStepsAsync(existing)).Should().Equal(before);
    }

    [Theory]
    [InlineData("""{"type":"obs_hotkey","hotkey_name":"OBSBasic.Screenshot"}""")]
    [InlineData("""{"type":"obs_request","request_type":"SaveReplayBuffer"}""")]
    [InlineData("""{"type":"obs_request_batch","requests":[{"request_type":"GetVersion"}]}""")]
    public async Task A_helper_without_the_right_still_saves_other_obs_steps(string step)
    {
        using IDisposable acting = AsHelper();
        Result<PipelineDto> created = await Build(mayBroadcast: false)
            .CreateAsync(Channel.ToString(), NewPipeline(step));

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        (await StoredStepsAsync(created.Value.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_helper_edits_around_the_streamers_own_step()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);

        using IDisposable acting = AsHelper();
        Result<PipelineDto> updated = await Build(mayBroadcast: false)
            .UpdateAsync(
                Channel.ToString(),
                id,
                // The same step with its fields in another order is still the same step.
                new()
                {
                    GraphJsonCache = Graph(Bye, """{"action":"stop","type":"obs_streaming"}"""),
                }
            );

        updated.IsSuccess.Should().BeTrue(updated.ErrorMessage);
        List<string> steps = await StoredStepsAsync(id);
        steps.Should().HaveCount(2);
        steps[0].Should().Contain("bye");
        steps[1].Should().Contain("obs_streaming");
    }

    [Theory]
    [InlineData(Hello, """{"type":"obs_streaming","action":"toggle"}""")]
    [InlineData(EndStream, EndStream)]
    public async Task A_helper_cannot_change_or_copy_the_streamers_own_step(
        string first,
        string second
    )
    {
        Guid id = await SavedByStreamerAsync(EndStream);
        List<string> before = await StoredStepsAsync(id);

        using IDisposable acting = AsHelper();
        Result<PipelineDto> updated = await Build(mayBroadcast: false)
            .UpdateAsync(Channel.ToString(), id, new() { GraphJsonCache = Graph(first, second) });

        updated.ErrorCode.Should().Be("FORBIDDEN");
        (await StoredStepsAsync(id)).Should().Equal(before);
    }

    [Fact]
    public async Task A_step_known_only_from_its_row_counts_as_saved()
    {
        Guid id = await SavedByStreamerAsync(Hello, EndStream);
        PipelineEntity row = await _db.Pipelines.SingleAsync();
        row.GraphJsonCache = null;
        await _db.SaveChangesAsync();

        using IDisposable acting = AsHelper();
        Result<PipelineDto> updated = await Build(mayBroadcast: false)
            .UpdateAsync(Channel.ToString(), id, new() { GraphJsonCache = Graph(Bye, EndStream) });

        updated.IsSuccess.Should().BeTrue(updated.ErrorMessage);
        (await StoredStepsAsync(id))[0].Should().Contain("bye");
    }

    [Fact]
    public async Task A_person_with_the_right_and_the_bot_itself_save_the_step()
    {
        using (AsHelper())
        {
            Result<PipelineDto> byPerson = await Build(mayBroadcast: true)
                .CreateAsync(Channel.ToString(), NewPipeline(EndStream));
            byPerson.IsSuccess.Should().BeTrue(byPerson.ErrorMessage);
        }
        Result<PipelineDto> byBot = await Build(mayBroadcast: false)
            .CreateAsync(Channel.ToString(), NewPipeline(EndStream));

        byBot.IsSuccess.Should().BeTrue(byBot.ErrorMessage);
        (await _db.PipelineSteps.CountAsync()).Should().Be(2);
    }
}
