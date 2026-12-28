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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// Proves the ONE event-response execution path every trigger source dispatches through: an enabled
/// <c>chat_message</c> row sends the RESOLVED template; an enabled <c>pipeline</c> row runs the bound
/// pipeline's cached graph with the trigger's variables and attribution; an <c>overlay</c> row pushes the
/// resolved message + metadata to the overlay notifier and never posts to chat; a disabled row, a
/// <c>none</c> row, a blank template, a disabled pipeline, or a dangling pipeline id all do nothing — and
/// an executor failure never escapes into the caller (the event bus must not see it).
/// </summary>
public sealed class EventResponseExecutorTests
{
    private static readonly Guid Tenant = Guid.Parse("019f3a00-1111-7000-8000-000000000001");

    private static (
        EventResponseExecutor Executor,
        SupporterTestDbContext Db,
        IChatProvider Chat,
        IPipelineEngine Engine,
        IEventResponseOverlayNotifier Overlay
    ) Build(
        ITtsDispatchService? tts = null,
        IChatOverlayLineSender? lineSender = null,
        IOutboundSanctionAccessor? sanctions = null,
        IBotMessageTagLedger? tags = null,
        bool substituteVariables = false
    )
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();

        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                string template = callInfo.ArgAt<string>(0);
                if (!substituteVariables)
                    return Task.FromResult($"resolved:{template}");

                foreach (
                    KeyValuePair<string, string> pair in callInfo.ArgAt<
                        IDictionary<string, string>
                    >(1)
                )
                    template = template.Replace("{" + pair.Key + "}", pair.Value);

                return Task.FromResult(template);
            });

        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        IEventResponseOverlayNotifier overlay = Substitute.For<IEventResponseOverlayNotifier>();

        EventResponseExecutor executor = new(
            db,
            engine,
            templates,
            TestReplyDispatcher.OverProvider(chat, lineSender, tags: tags),
            sanctions ?? new OutboundSanctionAccessor(),
            overlay,
            tts ?? Substitute.For<ITtsDispatchService>(),
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance
        );
        return (executor, db, chat, engine, overlay);
    }

    private static async Task SeedResponseAsync(
        SupporterTestDbContext db,
        string eventType,
        string responseType,
        string? message = null,
        Guid? pipelineId = null,
        bool enabled = true,
        bool speakWithTts = false,
        ReplyDelivery? delivery = null
    )
    {
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = eventType,
                ResponseType = responseType,
                Message = message,
                PipelineId = pipelineId,
                IsEnabled = enabled,
                SpeakWithTts = speakWithTts,
                ReplyDelivery = delivery,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_response_aimed_at_the_overlay_puts_its_line_there_and_sends_nothing_to_chat()
    {
        RecordingChatOverlayLineSender lines = new();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(lineSender: lines);
        await SeedResponseAsync(
            db,
            "stream.online",
            "chat_message",
            message: "We're live!",
            delivery: new(ReplyTarget.Overlay, Html: false)
        );

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        lines.Lines.Should().ContainSingle().Which.Text.Should().Be("resolved:We're live!");
    }

    [Fact]
    public async Task Going_live_on_kick_names_kick_as_the_platform()
    {
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(substituteVariables: true);
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Guid.CreateVersion7(),
                Provider = AuthEnums.Platform.Kick,
                ExternalChannelId = "555",
                Name = "streamer",
                NameNormalized = "streamer",
            }
        );
        await SeedResponseAsync(db, "stream.online", "chat_message", message: "Live on {provider}");

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        await chat.Received(1)
            .SendMessageAsync(Tenant, "Live on kick", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_response_aimed_at_both_sends_the_chat_line_and_the_overlay_line()
    {
        RecordingChatOverlayLineSender lines = new();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(lineSender: lines);
        await SeedResponseAsync(
            db,
            "stream.online",
            "chat_message",
            message: "We're live!",
            delivery: new(ReplyTarget.Both, Html: false)
        );

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        await chat.Received(1)
            .SendMessageAsync(Tenant, "resolved:We're live!", Arg.Any<CancellationToken>());
        lines.Lines.Should().ContainSingle().Which.Text.Should().Be("resolved:We're live!");
    }

    [Fact]
    public async Task A_response_aimed_nowhere_sends_nothing()
    {
        RecordingChatOverlayLineSender lines = new();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(lineSender: lines);
        await SeedResponseAsync(
            db,
            "stream.online",
            "chat_message",
            message: "We're live!",
            delivery: new(ReplyTarget.None)
        );

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        lines.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task A_response_with_no_delivery_set_sends_to_chat_and_never_touches_the_overlay()
    {
        RecordingChatOverlayLineSender lines = new();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(lineSender: lines);
        await SeedResponseAsync(db, "stream.online", "chat_message", message: "We're live!");

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        await chat.Received(1)
            .SendMessageAsync(Tenant, "resolved:We're live!", Arg.Any<CancellationToken>());
        lines.Lines.Should().BeEmpty();
    }

    // Stoney: "one of the things i NEED to see are the raid messages". The dashboard hides every fun line while
    // fun replies are off, so an automatic line is never tagged as one.
    [Fact]
    public async Task A_raid_response_line_is_need_to_know_so_the_fun_switch_never_hides_it()
    {
        BotMessageTagLedger tags = new(TimeProvider.System);
        (EventResponseExecutor executor, SupporterTestDbContext db, _, _, _) = Build(tags: tags);
        await SeedResponseAsync(db, "channel.raid", "chat_message", message: "Welcome raiders!");

        await executor.ExecuteAsync(Tenant, "channel.raid", null, "Raider", new());

        tags.Find(Tenant, "resolved:Welcome raiders!")
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.NeedToKnow, null));
    }

    [Fact]
    public async Task A_response_chat_write_runs_under_an_event_response_sanction()
    {
        OutboundSanctionAccessor sanctions = new();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(sanctions: sanctions);
        OutboundSanction? during = null;
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                during = sanctions.Current;
                return true;
            });
        await SeedResponseAsync(db, "stream.online", "chat_message", message: "We're live!");

        await executor.ExecuteAsync(Tenant, "stream.online", null, "Streamer", new());

        during.Should().NotBeNull();
        during!.Basis.Should().Be(OutboundSanctionBasis.ChannelConfiguration);
        during.Detail.Should().Be("event_response:stream.online");
        sanctions.Current.Should().BeNull();
    }

    [Fact]
    public async Task An_enabled_chat_message_row_sends_the_resolved_template()
    {
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build();
        await SeedResponseAsync(db, "stream.online", "chat_message", message: "We're live!");

        await executor.ExecuteAsync(
            Tenant,
            "stream.online",
            userId: null,
            userDisplayName: "Streamer",
            new(StringComparer.OrdinalIgnoreCase) { ["title"] = "Birds" }
        );

        await chat.Received(1)
            .SendMessageAsync(Tenant, "resolved:We're live!", Arg.Any<CancellationToken>());
    }

    private static readonly Dictionary<string, string> GiftVariables = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["user"] = "Gifter",
        ["count"] = "5",
    };

    [Fact]
    public async Task A_chat_message_row_with_tts_sends_chat_and_speaks_the_same_resolved_text_in_the_channel_voice()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "voice",
                        "edge",
                        10,
                        1000,
                        null
                    )
                )
            );
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(tts);
        await SeedResponseAsync(
            db,
            "channel.subscription.gift",
            "chat_message",
            message: "{user} gifted {count} subs!",
            speakWithTts: true
        );

        await executor.ExecuteAsync(
            Tenant,
            "channel.subscription.gift",
            userId: "123",
            userDisplayName: "Gifter",
            GiftVariables
        );

        await chat.Received(1)
            .SendMessageAsync(
                Tenant,
                "resolved:{user} gifted {count} subs!",
                Arg.Any<CancellationToken>()
            );
        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.BroadcasterId == Tenant
                    && r.Text == "resolved:{user} gifted {count} subs!"
                    && r.RequestedByTwitchUserId == string.Empty
                    && r.VoiceIdOverride == null
                    && r.CommunityStanding == "viewer"
                    && r.SpokenNames != null
                    && r.SpokenNames.Contains("Gifter")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("twitch", false)]
    [InlineData("youtube", true)]
    [InlineData("kick", true)]
    public async Task A_spoken_cheer_from_another_platform_is_marked_as_money(
        string provider,
        bool paidInMoney
    )
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TtsDispatchOutcome>("TTS is disabled.", "FORBIDDEN"));
        (EventResponseExecutor executor, SupporterTestDbContext db, _, _, _) = Build(tts);
        await SeedResponseAsync(
            db,
            "channel.cheer",
            "chat_message",
            message: "Thanks {user}!",
            speakWithTts: true
        );

        await executor.ExecuteAsync(
            Tenant,
            "channel.cheer",
            userId: "123",
            userDisplayName: "Cheerer",
            new() { ["user.bits"] = "550", ["provider"] = provider }
        );

        seen.Should().NotBeNull();
        seen?.BitsAmount.Should().Be(550);
        seen?.PaidInMoney.Should().Be(paidInMoney);
    }

    [Fact]
    public async Task A_resub_with_a_message_speaks_the_announcement_in_the_bot_voice_and_the_message_in_the_chatters_voice()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "voice",
                        "edge",
                        10,
                        1000,
                        null
                    )
                )
            );
        (EventResponseExecutor executor, SupporterTestDbContext db, _, _, _) = Build(
            tts,
            substituteVariables: true
        );
        await SeedResponseAsync(
            db,
            "channel.subscription.message",
            "chat_message",
            message: "{user} resubscribed for {months} months!{also_said}",
            speakWithTts: true
        );

        await executor.ExecuteAsync(
            Tenant,
            "channel.subscription.message",
            userId: "ifillz-1",
            userDisplayName: "iFillz",
            new()
            {
                ["user"] = "iFillz",
                ["months"] = "55",
                ["message"] = "hype train",
                ["also_said"] = " They also said: \"hype train\"",
            }
        );

        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Segments != null
                    && r.Segments.Count == 2
                    && r.Segments[0].Text == "iFillz resubscribed for 55 months! They also said:"
                    && r.Segments[0].Speaker == TtsSpeaker.Bot
                    && r.Segments[1].Text == "hype train"
                    && r.Segments[1].Speaker == TtsSpeaker.Viewer
                    && r.Segments[1].SpeakerTwitchUserId == "ifillz-1"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_event_response_read_aloud_says_the_display_name_while_chat_keeps_the_login()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "voice",
                        "edge",
                        10,
                        1000,
                        null
                    )
                )
            );
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(tts, substituteVariables: true);
        await SeedResponseAsync(
            db,
            "channel.follow",
            "chat_message",
            message: "Thanks for the follow @{user.name}!",
            speakWithTts: true
        );

        await executor.ExecuteAsync(
            Tenant,
            "channel.follow",
            userId: "alice-1",
            userDisplayName: "アリス",
            new() { ["user"] = "アリス", ["user.name"] = "alice" }
        );

        await chat.Received(1)
            .SendMessageAsync(
                Tenant,
                "Thanks for the follow @alice!",
                Arg.Any<CancellationToken>()
            );
        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Text == "Thanks for the follow @アリス!"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_chat_message_row_without_tts_never_reaches_tts()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build(tts);
        await SeedResponseAsync(
            db,
            "channel.subscription.gift",
            "chat_message",
            message: "{user} gifted {count} subs!"
        );

        await executor.ExecuteAsync(
            Tenant,
            "channel.subscription.gift",
            userId: "123",
            userDisplayName: "Gifter",
            GiftVariables
        );

        await chat.Received(1)
            .SendMessageAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
    }

    [Fact]
    public async Task A_tts_rejection_or_crash_still_sends_the_chat_message()
    {
        ITtsDispatchService rejecting = Substitute.For<ITtsDispatchService>();
        rejecting
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TtsDispatchOutcome>(
                    "TTS is disabled for this channel.",
                    "FEATURE_DISABLED"
                )
            );
        ITtsDispatchService crashing = Substitute.For<ITtsDispatchService>();
        crashing
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<TtsDispatchOutcome>>>(_ =>
                throw new InvalidOperationException("synth down")
            );

        foreach (ITtsDispatchService tts in new[] { rejecting, crashing })
        {
            (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
                Build(tts);
            await SeedResponseAsync(
                db,
                "channel.subscription.gift.received",
                "chat_message",
                message: "Thanks for the gift!",
                speakWithTts: true
            );

            Func<Task> act = () =>
                executor.ExecuteAsync(
                    Tenant,
                    "channel.subscription.gift.received",
                    userId: "123",
                    userDisplayName: "Gifter",
                    GiftVariables
                );

            await act.Should().NotThrowAsync();
            await chat.Received(1)
                .SendMessageAsync(
                    Tenant,
                    "resolved:Thanks for the gift!",
                    Arg.Any<CancellationToken>()
                );
            await tts.Received(1)
                .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task An_enabled_pipeline_row_runs_the_cached_graph_with_the_triggers_variables()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            IPipelineEngine engine,
            _
        ) = Build();
        Guid pipelineId = Guid.CreateVersion7();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Tenant,
                Name = "online flow",
                GraphJsonCache = """{"steps":[]}""",
            }
        );
        await db.SaveChangesAsync();
        await SeedResponseAsync(db, "stream.online", "pipeline", pipelineId: pipelineId);

        await executor.ExecuteAsync(
            Tenant,
            "stream.online",
            userId: "42",
            userDisplayName: "Streamer",
            new(StringComparer.OrdinalIgnoreCase) { ["title"] = "Birds" }
        );

        await engine
            .Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(r =>
                    r.BroadcasterId == Tenant
                    && r.PipelineId == pipelineId
                    && r.PipelineJson == """{"steps":[]}"""
                    && r.TriggeredByUserId == "42"
                    && r.TriggeredByDisplayName == "Streamer"
                    && r.InitialVariables["title"] == "Birds"
                    && r.InitialVariables["event.name"] == "stream.online"
                ),
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, "chat_message", "configured but disabled")]
    [InlineData(true, "none", "explicitly set to do nothing")]
    public async Task A_row_that_must_not_fire_does_nothing(
        bool enabled,
        string responseType,
        string because
    )
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            IPipelineEngine engine,
            _
        ) = Build();
        await SeedResponseAsync(db, "stream.online", responseType, "hi chat", enabled: enabled);

        await executor.ExecuteAsync(Tenant, "stream.online", null, null, []);

        await chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, Arg.Any<CancellationToken>());
        await engine
            .DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default!, Arg.Any<CancellationToken>());
        because.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_blank_template_on_an_event_without_tone_lines_or_a_dangling_pipeline_id_does_nothing()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            IPipelineEngine engine,
            _
        ) = Build();
        // stream.offline has no tone lines, so a blank own row has nothing to pick (a follow would speak its tone).
        await SeedResponseAsync(db, "stream.offline", "chat_message", message: "   ");
        await SeedResponseAsync(
            db,
            "channel.cheer",
            "pipeline",
            pipelineId: Guid.CreateVersion7() // no such Pipeline row
        );

        await executor.ExecuteAsync(Tenant, "stream.offline", null, null, []);
        await executor.ExecuteAsync(Tenant, "channel.cheer", null, null, []);

        await chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, Arg.Any<CancellationToken>());
        await engine
            .DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_enabled_overlay_row_notifies_the_overlay_and_never_posts_to_chat()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            IPipelineEngine engine,
            IEventResponseOverlayNotifier overlay
        ) = Build();
        await SeedResponseAsync(db, "channel.follow", "overlay", message: "{{user}} followed!");

        await executor.ExecuteAsync(
            Tenant,
            "channel.follow",
            userId: "9",
            userDisplayName: "Newcomer",
            new(StringComparer.OrdinalIgnoreCase) { ["user"] = "Newcomer" }
        );

        await overlay
            .Received(1)
            .NotifyAsync(
                Tenant,
                "channel.follow",
                "resolved:{{user}} followed!",
                Arg.Any<IReadOnlyDictionary<string, string>>(),
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, Arg.Any<CancellationToken>());
        await engine
            .DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_disabled_pipeline_bound_to_an_enabled_event_response_does_not_run()
    {
        (
            EventResponseExecutor executor,
            SupporterTestDbContext db,
            IChatProvider chat,
            IPipelineEngine engine,
            _
        ) = Build();
        Guid pipelineId = Guid.CreateVersion7();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Tenant,
                Name = "disabled flow",
                GraphJsonCache = """{"steps":[]}""",
                IsEnabled = false,
            }
        );
        await db.SaveChangesAsync();
        await SeedResponseAsync(db, "stream.online", "pipeline", pipelineId: pipelineId);

        await executor.ExecuteAsync(Tenant, "stream.online", null, null, []);

        await engine
            .DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default!, Arg.Any<CancellationToken>());
        await chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_send_failure_is_swallowed_never_thrown_into_the_event_bus()
    {
        (EventResponseExecutor executor, SupporterTestDbContext db, IChatProvider chat, _, _) =
            Build();
        await SeedResponseAsync(db, "stream.online", "chat_message", message: "boom");
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<bool>>(_ => throw new InvalidOperationException("chat down"));

        Func<Task> act = () => executor.ExecuteAsync(Tenant, "stream.online", null, null, []);

        await act.Should().NotThrowAsync();
    }
}
