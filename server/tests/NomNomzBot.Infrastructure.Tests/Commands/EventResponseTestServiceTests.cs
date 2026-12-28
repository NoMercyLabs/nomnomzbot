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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A test fire runs a sample event through the channel's real event response and its pipeline, presentation
/// only, and reports what was presented. These tests drive the real <see cref="EventResponseTestService"/> over
/// the real executor and template resolver; only the outside world (chat, the pipeline engine, TTS, the overlay
/// presence) is a stand-in.
/// </summary>
public sealed class EventResponseTestServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("019f3a00-2222-7000-8000-000000000001");
    private static readonly Guid Caller = Guid.Parse("019f3a00-2222-7000-8000-000000000002");

    private sealed record Rig(
        EventResponseTestService Service,
        SupporterTestDbContext Db,
        IChatProvider Chat,
        IPipelineEngine Engine,
        IEventResponseOverlayNotifier Overlay,
        ITtsDispatchService Tts,
        IOverlayPresenceRegistry Presence
    );

    private static async Task<Rig> BuildAsync(
        bool overlayAttached = true,
        bool readUsernames = true,
        ICommandInvoker? invoker = null,
        ICurrentTenantService? requestTenant = null,
        IApplicationDbContext? requestDb = null
    )
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        await SeedCallerAsync(db);

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        TemplateResolver templates = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<TemplateResolver>.Instance,
            TimeProvider.System
        );

        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        IEventResponseOverlayNotifier overlay = Substitute.For<IEventResponseOverlayNotifier>();
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v", "p", 1, 1, null)
                )
            );
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsOverlayConnected(Tenant).Returns(overlayAttached);

        EventResponseTestService service = new(
            requestDb ?? db,
            engine,
            templates,
            TestReplyDispatcher.OverProvider(chat),
            new OutboundSanctionAccessor(),
            overlay,
            tts,
            invoker ?? Substitute.For<ICommandInvoker>(),
            presence,
            NullLogger<EventResponseExecutor>.Instance,
            ttsConfig: TtsSettings(readUsernames),
            tenant: requestTenant
        );
        return new(service, db, chat, engine, overlay, tts, presence);
    }

    private static ITtsConfigService TtsSettings(bool readUsernames)
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsConfigDto(
                        true,
                        "managed",
                        "edge",
                        null,
                        500,
                        "everyone",
                        false,
                        readUsernames,
                        false,
                        false,
                        null,
                        true,
                        false,
                        false,
                        null,
                        false,
                        0,
                        null,
                        null
                    )
                )
            );
        return config;
    }

    private static async Task SeedCallerAsync(IApplicationDbContext db)
    {
        db.Users.Add(
            new()
            {
                Id = Caller,
                TwitchUserId = "4242",
                Username = "stoney_eagle",
                UsernameNormalized = "stoney_eagle",
                DisplayName = "Stoney_Eagle",
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task SeedResponseAsync(
        IApplicationDbContext db,
        string eventType,
        string responseType,
        string? message = null,
        Guid? pipelineId = null,
        bool enabled = true,
        bool speakWithTts = false,
        Guid? channelId = null
    )
    {
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channelId ?? Tenant,
                EventType = eventType,
                ResponseType = responseType,
                Message = message,
                PipelineId = pipelineId,
                IsEnabled = enabled,
                SpeakWithTts = speakWithTts,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_raid_fires_with_the_caller_as_raider_and_25_viewers_resolved_in_the_chat_line()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Welcome {user} and your {viewers} raiders!"
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.ChatLine.Should().Be("Welcome Stoney_Eagle and your 25 raiders!");
        result.Value.ChatMessagesSent.Should().Be(1);
        result.Value.Variables["viewers"].Should().Be("25");
        result.Value.Variables["user"].Should().Be("Stoney_Eagle");
        await rig
            .Chat.Received(1)
            .SendMessageAsync(
                Tenant,
                "Welcome Stoney_Eagle and your 25 raiders!",
                Arg.Any<CancellationToken>()
            );
        result.Value.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task A_response_that_speaks_reports_the_spoken_text_as_the_chat_line()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Raid by {user}: {viewers}",
            speakWithTts: true
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.TtsQueued.Should().Be(1);
        result.Value.TtsText.Should().Be("Raid by Stoney_Eagle: 25");
        await rig
            .Tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Text == "Raid by Stoney_Eagle: 25"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_refused_speech_request_carries_the_refusal_reason_in_the_result()
    {
        Rig rig = await BuildAsync();
        rig.Tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TtsDispatchOutcome>(
                    "TTS on this channel needs at least 500 bits.",
                    "FORBIDDEN"
                )
            );
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Raid by {user}",
            speakWithTts: true
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.TtsQueued.Should().Be(0);
        result.Value.TtsText.Should().BeNull();
        result
            .Value.SpeechLines.Should()
            .Equal(
                new EventResponseTestSpeechLine(
                    "Raid by Stoney_Eagle",
                    "TTS on this channel needs at least 500 bits."
                )
            );
    }

    [Fact]
    public async Task A_cheer_response_gives_the_speech_gate_the_bits_of_the_cheer()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.cheer",
            "chat_message",
            "{user} cheered {bits} bits!",
            speakWithTts: true
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.cheer",
            Caller
        );

        result.Value.Variables["bits"].Should().Be("100");
        await rig
            .Tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.BitsAmount == 100),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_pipeline_response_reports_the_line_its_send_message_step_sent_and_its_speech_request()
    {
        Rig rig = await BuildAsync();
        await SeedPipelineResponseAsync(
            rig,
            new()
            {
                StepIndex = 0,
                ActionType = "send_message",
                Succeeded = true,
                Duration = TimeSpan.Zero,
                Output = "Stoney_Eagle just followed!",
            },
            new()
            {
                StepIndex = 1,
                ActionType = "play_tts",
                Succeeded = true,
                Duration = TimeSpan.Zero,
            }
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.PipelineSteps[0].Output.Should().Be("Stoney_Eagle just followed!");
        result.Value.SpeechLines.Should().Equal(new EventResponseTestSpeechLine(null, null));
    }

    [Fact]
    public async Task A_refused_play_tts_step_carries_its_failure_message_as_the_refusal_reason()
    {
        Rig rig = await BuildAsync();
        await SeedPipelineResponseAsync(
            rig,
            new StepExecutionLog
            {
                StepIndex = 0,
                ActionType = "play_tts",
                Succeeded = false,
                Duration = TimeSpan.Zero,
                ErrorMessage = "The TTS provider returned no audio.",
            }
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result
            .Value.SpeechLines.Should()
            .Equal(new EventResponseTestSpeechLine(null, "The TTS provider returned no audio."));
    }

    private static async Task SeedPipelineResponseAsync(Rig rig, params StepExecutionLog[] logs)
    {
        await SeedRaidPipelineAsync(rig.Db, Tenant);
        EngineCompletes(rig.Engine, logs);
    }

    private static async Task SeedRaidPipelineAsync(IApplicationDbContext db, Guid channelId)
    {
        Guid pipelineId = Guid.CreateVersion7();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = channelId,
                Name = "Incoming Raid",
                GraphJsonCache = """{"steps":[]}""",
            }
        );
        await db.SaveChangesAsync();
        await SeedResponseAsync(
            db,
            "channel.raid",
            "pipeline",
            pipelineId: pipelineId,
            channelId: channelId
        );
    }

    private static void EngineCompletes(IPipelineEngine engine, params StepExecutionLog[] logs) =>
        engine
            .ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(
                    new PipelineExecutionResult
                    {
                        ExecutionId = "x",
                        Outcome = PipelineOutcome.Completed,
                        Duration = TimeSpan.Zero,
                        StepLogs = logs,
                    }
                )
            );

    [Fact]
    public async Task A_test_on_a_linked_channel_runs_the_main_channels_response_without_the_tenant_filter()
    {
        using LinkedChannelsDatabase database = new();
        await using (AppDbContext seed = database.NewContext())
        {
            await SeedCallerAsync(seed);
            await SeedRaidPipelineAsync(seed, LinkedChannelsDatabase.Twitch);
        }
        CurrentTenantService tenant = new();
        tenant.SetTenant(LinkedChannelsDatabase.YouTube);
        await using AppDbContext requestDb = database.NewRequestContext(tenant);
        Rig rig = await BuildAsync(requestTenant: tenant, requestDb: requestDb);
        rig.Presence.IsOverlayConnected(LinkedChannelsDatabase.Twitch).Returns(true);
        EngineCompletes(rig.Engine);
        List<(Guid Channel, Guid? Filter)> runs = [];
        rig.Engine.When(engine =>
                engine.ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            )
            .Do(call =>
                runs.Add((call.Arg<PipelineRequest>().BroadcasterId, tenant.BroadcasterId))
            );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            LinkedChannelsDatabase.YouTube,
            "channel.raid",
            Caller
        );

        runs.Should().Equal((LinkedChannelsDatabase.YouTube, null));
        result.Value.Warnings.Should().BeEmpty("the main channel has the response and the overlay");
        tenant
            .BroadcasterId.Should()
            .Be(LinkedChannelsDatabase.YouTube, "the request keeps its own channel afterwards");
    }

    [Fact]
    public async Task A_spoken_response_has_one_accepted_speech_line()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Raid by {user}",
            speakWithTts: true
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.TtsQueued.Should().Be(1);
        result
            .Value.SpeechLines.Should()
            .Equal(new EventResponseTestSpeechLine("Raid by Stoney_Eagle", null));
    }

    [Fact]
    public async Task A_cheer_sample_with_a_message_reads_the_also_said_clause_like_a_real_event()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.cheer",
            "chat_message",
            "{user} cheered {bits} bits! Thanks!{also_said}"
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.cheer",
            Caller
        );

        result.Value.Variables["message"].Should().Be("Great stream!");
        result.Value.Variables["also_said"].Should().Be(" They also said: \"Great stream!\"");
        result.Value.ChatLine.Should().EndWith("Thanks! They also said: \"Great stream!\"");
    }

    [Fact]
    public async Task A_disabled_response_returns_the_warning_and_presents_nothing()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Welcome {user}",
            enabled: false
        );

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Contain(EventResponseTestWarnings.ResponseDisabled);
        result.Value.ChatLine.Should().BeNull();
        result.Value.ChatMessagesSent.Should().Be(0);
        result.Value.Alerts.Should().BeEmpty();
        result.Value.PipelineSteps.Should().BeEmpty();
        await rig.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task A_preview_of_a_live_spoken_response_sends_nothing_to_chat_speech_overlay_or_pipeline()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Raid by {user}: {viewers}",
            speakWithTts: true
        );

        Result<EventResponseTestResult> result = await rig.Service.PreviewAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Variables["user"].Should().Be("Stoney_Eagle");
        result.Value.Variables["viewers"].Should().Be("25");
        result.Value.ChatLine.Should().Be("Raid by Stoney_Eagle: 25");
        result.Value.TtsText.Should().BeNull();
        result.Value.ChatMessagesSent.Should().Be(0);
        result.Value.TtsQueued.Should().Be(0);
        result.Value.OverlaysShown.Should().Be(0);
        result.Value.SpeechLines.Should().BeEmpty();
        result.Value.Warnings.Should().NotContain(EventResponseTestWarnings.ResponseDisabled);
        await rig.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        await rig.Tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
        await rig
            .Overlay.DidNotReceiveWithAnyArgs()
            .NotifyAsync(default, default!, default!, default!);
        await rig.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
    }

    [Fact]
    public async Task A_preview_still_names_a_disabled_response_and_an_unknown_event()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(rig.Db, "channel.raid", "chat_message", "Hi", enabled: false);

        Result<EventResponseTestResult> disabled = await rig.Service.PreviewAsync(
            Tenant,
            "channel.raid",
            Caller
        );
        Result<EventResponseTestResult> unknown = await rig.Service.PreviewAsync(
            Tenant,
            "channel.not_a_real_event",
            Caller
        );

        disabled.Value.Warnings.Should().Contain(EventResponseTestWarnings.ResponseDisabled);
        unknown.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_channel_with_no_row_for_the_event_is_reported_as_disabled()
    {
        Rig rig = await BuildAsync();

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.Warnings.Should().Contain(EventResponseTestWarnings.ResponseDisabled);
        await rig.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task No_attached_overlay_browser_source_returns_the_warning_and_an_attached_one_does_not()
    {
        Rig detached = await BuildAsync(overlayAttached: false);
        await SeedResponseAsync(detached.Db, "channel.raid", "chat_message", "Hi {user}");
        Rig attached = await BuildAsync(overlayAttached: true);
        await SeedResponseAsync(attached.Db, "channel.raid", "chat_message", "Hi {user}");

        Result<EventResponseTestResult> none = await detached.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );
        Result<EventResponseTestResult> some = await attached.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        none.Value.Warnings.Should().Contain(EventResponseTestWarnings.NoOverlaySource);
        some.Value.Warnings.Should().NotContain(EventResponseTestWarnings.NoOverlaySource);
    }

    [Fact]
    public async Task An_overlay_response_reports_the_alert_it_sent_resolved()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(rig.Db, "channel.raid", "overlay", "{user} raids with {viewers}");

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.OverlaysShown.Should().Be(1);
        result
            .Value.Alerts.Should()
            .ContainSingle()
            .Which.Should()
            .Be("Stoney_Eagle raids with 25");
        await rig
            .Overlay.Received(1)
            .NotifyAsync(
                Tenant,
                "channel.raid",
                "Stoney_Eagle raids with 25",
                Arg.Any<IReadOnlyDictionary<string, string>>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_pipeline_response_runs_the_pipeline_with_the_sample_and_reports_each_step()
    {
        Rig rig = await BuildAsync();
        Guid pipelineId = Guid.CreateVersion7();
        rig.Db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Tenant,
                Name = "Incoming Raid",
                GraphJsonCache = """{"steps":[]}""",
            }
        );
        await rig.Db.SaveChangesAsync();
        await SeedResponseAsync(rig.Db, "channel.raid", "pipeline", pipelineId: pipelineId);
        PipelineRequest? seen = null;
        rig.Engine.ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                seen = call.Arg<PipelineRequest>();
                return Task.FromResult(
                    new PipelineExecutionResult
                    {
                        ExecutionId = "x",
                        Outcome = PipelineOutcome.Completed,
                        Duration = TimeSpan.Zero,
                        StepLogs =
                        [
                            new()
                            {
                                StepIndex = 0,
                                ActionType = "send_message",
                                Succeeded = true,
                                Duration = TimeSpan.Zero,
                            },
                            new()
                            {
                                StepIndex = 1,
                                ActionType = "play_tts",
                                Succeeded = false,
                                Duration = TimeSpan.Zero,
                                ErrorMessage = "no voice",
                            },
                        ],
                    }
                );
            });

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        seen.Should().NotBeNull();
        seen!.InitialVariables["viewers"].Should().Be("25");
        seen.InitialVariables["event.name"].Should().Be("channel.raid");
        seen.TriggeredByDisplayName.Should().Be("Stoney_Eagle");
        result.Value.PipelineSteps.Should().HaveCount(2);
        result
            .Value.PipelineSteps[0]
            .Should()
            .Be(new EventResponseTestStep(0, "send_message", true, null));
        result
            .Value.PipelineSteps[1]
            .Should()
            .Be(new EventResponseTestStep(1, "play_tts", false, "no voice"));
        result.Value.Warnings.Should().NotContain(EventResponseTestWarnings.NoPipeline);
    }

    [Fact]
    public async Task A_pipeline_response_with_no_pipeline_returns_the_warning()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(rig.Db, "channel.raid", "pipeline", pipelineId: null);

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        result.Value.Warnings.Should().Contain(EventResponseTestWarnings.NoPipeline);
        result.Value.PipelineSteps.Should().BeEmpty();
        await rig.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
    }

    [Fact]
    public async Task A_test_fire_is_presentation_only_it_writes_no_row_and_wakes_no_parked_run()
    {
        Rig rig = await BuildAsync();
        await SeedResponseAsync(rig.Db, "channel.raid", "chat_message", "Hi {user}");
        int activityBefore = await rig.Db.ChannelEvents.CountAsync();
        rig.Db.ChangeTracker.Clear();

        await rig.Service.FireAsync(Tenant, "channel.raid", Caller);

        (await rig.Db.ChannelEvents.CountAsync()).Should().Be(activityBefore);
        rig.Db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Should()
            .BeEmpty();
        await rig
            .Engine.DidNotReceiveWithAnyArgs()
            .ResumeSuspendedRunsForEventAsync(default, default!, default!);
    }

    [Fact]
    public async Task A_live_test_speaks_no_user_name_when_read_usernames_is_off()
    {
        Rig rig = await BuildAsync(readUsernames: false);
        await SeedResponseAsync(
            rig.Db,
            "channel.raid",
            "chat_message",
            "Raid by {user} with {viewers}",
            speakWithTts: true
        );

        await rig.Service.FireAsync(Tenant, "channel.raid", Caller);

        await rig
            .Tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Text == "Raid by with 25"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_live_test_of_a_bound_command_that_fails_returns_the_reason()
    {
        ICommandInvoker invoker = Substitute.For<ICommandInvoker>();
        invoker
            .InvokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<BindingTarget>(),
                Arg.Any<InvocationContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<InvocationOutcome>("The command is disabled.", "DISABLED"));
        Rig rig = await BuildAsync(invoker: invoker);
        EventResponse row = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Tenant,
            EventType = "channel.raid",
            ResponseType = "pipeline",
            IsEnabled = true,
        };
        row.SetBindingTarget(new(BindingTargetKind.Command, Guid.CreateVersion7().ToString()));
        rig.Db.EventResponses.Add(row);
        await rig.Db.SaveChangesAsync();

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.raid",
            Caller
        );

        EventResponseTestStep step = result.Value.PipelineSteps.Should().ContainSingle().Which;
        step.Succeeded.Should().BeFalse();
        step.ErrorMessage.Should().Be("The command is disabled.");
    }

    [Fact]
    public void The_service_reaches_no_currency_loyalty_counter_stats_hype_or_journal_service()
    {
        string[] forbidden =
        [
            "Currency",
            "Loyalty",
            "Counter",
            "Stats",
            "Hype",
            "Journal",
            "Activity",
            "EventBus",
            "Reward",
        ];

        IEnumerable<string> dependencies = typeof(EventResponseTestService)
            .GetConstructors()
            .Single()
            .GetParameters()
            .Select(p => p.ParameterType.Name);

        foreach (string dependency in dependencies)
            forbidden.Should().NotContain(f => dependency.Contains(f), dependency);
    }

    [Fact]
    public async Task An_event_type_outside_the_response_table_is_refused()
    {
        Rig rig = await BuildAsync();

        Result<EventResponseTestResult> result = await rig.Service.FireAsync(
            Tenant,
            "channel.not_a_real_event",
            Caller
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }
}
