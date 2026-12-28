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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

public class PipelineEngineTests
{
    private static readonly Guid TestChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");

    private static PipelineEngine CreateEngine(IChatProvider? chat = null)
    {
        chat ??= Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);

        IChannelRegistry? registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);

        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult((string)ci[0]));

        ICommandAction[] actions =
        [
            new StopAction(),
            new SetVariableAction(),
            new WaitAction(resolver),
            new ReplyThenFailAction(),
        ];

        ICommandCondition[] conditions = [new UserRoleCondition(), new RandomCondition()];

        // Tests pass PipelineJson directly — PipelineId is never set, so DB step lookup is never hit.
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();

        return new(
            db,
            registry,
            actions,
            conditions,
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
    }

    private static PipelineRequest BuildRequest(
        string json,
        Guid? broadcaster = null,
        string user = "user1"
    ) =>
        new()
        {
            BroadcasterId = broadcaster ?? TestChannel,
            TriggeredByUserId = user,
            TriggeredByDisplayName = "TestUser",
            PipelineJson = json,
            MessageId = "msg1",
            RawMessage = "",
        };

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Command_reply_switch_controls_exactly_one_tts_action(
        bool speakWithTts,
        int expectedSpeech
    )
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult((string)call[0]));
        ICommandAction speech = Substitute.For<ICommandAction>();
        speech.ActionType.Returns("play_tts");
        speech
            .ExecuteAsync(Arg.Any<PipelineExecutionContext>(), Arg.Any<ActionDefinition>())
            .Returns(ActionResult.Success());
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();
        PipelineEngine engine = new(
            db,
            registry,
            [
                new NomNomzBot.Infrastructure.Chat.PipelineActions.SendMessageAction(
                    chat,
                    resolver,
                    NomNomzBot.Infrastructure.Tests.Chat.TestReplyDispatcher.OverProvider(chat)
                ),
                speech,
            ],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        PipelineRequest request = new()
        {
            BroadcasterId = TestChannel,
            TriggeredByUserId = "viewer",
            TriggeredByDisplayName = "Viewer",
            PipelineJson = """{"steps":[{"action":{"type":"send_message","message":"hello"}}]}""",
            SpeakWithTts = speakWithTts,
        };

        await engine.ExecuteAsync(request);

        await chat.Received(1).SendMessageAsync(TestChannel, "hello", Arg.Any<CancellationToken>());
        await speech
            .Received(expectedSpeech)
            .ExecuteAsync(
                Arg.Any<PipelineExecutionContext>(),
                Arg.Is<ActionDefinition>(action => action.GetString("text") == "{tts.reply}")
            );
    }

    // A play_tts step is the instruction to speak. No switch on the command, timer or anything else overrides it
    // (Stoney, 2026-10-23: kitte's !tts step reported success and said nothing because the command's reply switch
    // was off). The switch only decides whether chat REPLIES are also spoken.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(null)]
    public async Task An_explicit_tts_step_always_speaks_whatever_the_reply_switch_says(
        bool? speakWithTts
    )
    {
        const int expectedSpeech = 1;
        ICommandAction speech = Substitute.For<ICommandAction>();
        speech.ActionType.Returns("play_tts");
        speech
            .ExecuteAsync(Arg.Any<PipelineExecutionContext>(), Arg.Any<ActionDefinition>())
            .Returns(ActionResult.Success());
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        PipelineEngine engine = new(
            db,
            registry,
            [speech],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        PipelineRequest request = new()
        {
            BroadcasterId = TestChannel,
            TriggeredByUserId = "viewer",
            TriggeredByDisplayName = "Viewer",
            PipelineJson = """{"steps":[{"action":{"type":"play_tts","text":"hello"}}]}""",
            SpeakWithTts = speakWithTts,
        };

        await engine.ExecuteAsync(request);

        await speech
            .Received(expectedSpeech)
            .ExecuteAsync(Arg.Any<PipelineExecutionContext>(), Arg.Any<ActionDefinition>());
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Reply_switch_queues_the_sent_text_through_play_tts(
        bool speakWithTts,
        int expectedSpeech
    )
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string template = call.ArgAt<string>(0);
                IDictionary<string, string> variables = call.ArgAt<IDictionary<string, string>>(1);
                return Task.FromResult(
                    template == "{tts.reply}" ? variables["tts.reply"] : template
                );
            });
        ITtsDispatchService dispatch = Substitute.For<ITtsDispatchService>();
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        5,
                        100,
                        "audio"
                    )
                )
            );
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();
        PipelineEngine engine = new(
            db,
            registry,
            [
                new NomNomzBot.Infrastructure.Chat.PipelineActions.SendMessageAction(
                    chat,
                    resolver,
                    NomNomzBot.Infrastructure.Tests.Chat.TestReplyDispatcher.OverProvider(chat)
                ),
                new PlayTtsAction(
                    resolver,
                    dispatch,
                    new Infrastructure.Sound.OverlayAudioLane(TimeProvider.System),
                    registry
                ),
            ],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        PipelineRequest request = new()
        {
            BroadcasterId = TestChannel,
            TriggeredByUserId = "viewer",
            TriggeredByDisplayName = "Viewer",
            PipelineJson = """{"steps":[{"action":{"type":"send_message","message":"hello"}}]}""",
            SpeakWithTts = speakWithTts,
        };

        await engine.ExecuteAsync(request);

        await chat.Received(1).SendMessageAsync(TestChannel, "hello", Arg.Any<CancellationToken>());
        await dispatch
            .Received(expectedSpeech)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(speak => speak.Text == "hello"),
                Arg.Any<CancellationToken>()
            );
    }

    // ─── Basic execution ──────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_EmptySteps_ReturnsCompleted()
    {
        PipelineEngine engine = CreateEngine();
        PipelineExecutionResult result = await engine.ExecuteAsync(
            BuildRequest("""{"steps":[]}""")
        );

        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    [Fact]
    public async Task ExecuteAsync_InvalidJson_ReturnsFailed()
    {
        PipelineEngine engine = CreateEngine();
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest("not-json"));

        result.Outcome.Should().Be(PipelineOutcome.Failed);
        result.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_NullDefinition_ReturnsCompleted()
    {
        // null JSON deserializes to null definition → treated as empty pipeline → Completed
        PipelineEngine engine = CreateEngine();
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest("null"));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownAction_ContinuesExecution()
    {
        PipelineEngine engine = CreateEngine();
        string json =
            """{"steps":[{"action":{"type":"does_not_exist"}},{"action":{"type":"stop"}}]}""";
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        // Unknown action fails the step; fail-CLOSED means the pipeline aborts after it.
        result.StepLogs.Should().HaveCount(1);
        result.StepLogs[0].Succeeded.Should().BeFalse();
    }

    // ─── Automation auto-provisioned pipelines ───────────────────────────────

    /// <summary>
    /// Proves the exact GraphJsonCache shape AutomationPairingService.EnsureStreamDeckActionPipelinesAsync
    /// writes for each auto-provisioned Stream Deck pipeline — {"steps":[{"action":{"type":"music_..."}}]}
    /// via JsonSerializer.Serialize(PipelineDefinition) — is not just valid JSON but actually reaches and
    /// runs a real ICommandAction through the real engine. This is the layer the DTO-level pairing tests
    /// and the isolated PipelineJson-wiring fix could never see: whether the auto-provisioned row a real
    /// Stream Deck button invokes actually executes anything, as opposed to completing with zero steps
    /// run (the exact silent-no-op failure mode this whole feature exists to close).
    /// </summary>
    [Fact]
    public async Task ExecuteAsync_AutoProvisionedMusicActionShape_ActuallyInvokesTheAction()
    {
        RecordingAction recorded = new();
        IChatProvider chat = Substitute.For<IChatProvider>();
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();

        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult((string)ci[0]));

        PipelineEngine engine = new(
            db,
            registry,
            [recorded],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );

        string graphJsonCache = System.Text.Json.JsonSerializer.Serialize(
            new PipelineDefinition { Steps = [new() { Action = new() { Type = "music_play" } }] }
        );

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(graphJsonCache));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        result
            .StepsExecuted.Should()
            .Be(1, "a zero-step Completed result is the silent no-op bug this closes");
        recorded
            .Invoked.Should()
            .BeTrue("the real music_play action must actually run, not just parse");
    }

    private sealed class RecordingAction : ICommandAction
    {
        public bool Invoked { get; private set; }
        public string ActionType => "music_play";

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Invoked = true;
            return Task.FromResult(ActionResult.Success());
        }
    }

    // ─── Stop action ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_StopAction_SetsShouldStopAndBreaks()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {"action":{"type":"stop"}},
                {"action":{"type":"stop"}}
              ]
            }
            """;

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        // Pipeline completes (not failed) but only one step ran
        result.StepsExecuted.Should().Be(1);
    }

    private sealed class ReplyThenFailAction : ICommandAction
    {
        public string ActionType => "reply_then_fail";

        public LocalizedText Category => new("pipeline.category.flow");

        public LocalizedText Description => new("pipeline.stop.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            ctx.RepliedToChat = true;
            return Task.FromResult(ActionResult.Failure("replied, then broke"));
        }
    }

    [Fact]
    public async Task ExecuteAsync_ActionThatRepliedThenFailed_ResultCarriesRepliedToChat()
    {
        PipelineEngine engine = CreateEngine();

        PipelineExecutionResult replied = await engine.ExecuteAsync(
            BuildRequest("""{"steps":[{"action":{"type":"reply_then_fail"}}]}""")
        );
        PipelineExecutionResult silent = await engine.ExecuteAsync(
            BuildRequest(
                """{"steps":[{"action":{"type":"set_variable","name":"a","value":"b"}}]}"""
            )
        );

        replied.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        replied.RepliedToChat.Should().BeTrue();
        silent.RepliedToChat.Should().BeFalse();
    }

    // ─── SetVariable ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_SetVariable_StoresInContext()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {"action":{"type":"set_variable","name":"myvar","value":"hello"}},
                {"action":{"type":"stop"}}
              ]
            }
            """;

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        // The second step is a deliberate `stop` — Stopped, not Completed (see the dedicated Stopped test).
        result.Outcome.Should().Be(PipelineOutcome.Stopped);
        result.StepLogs.Should().HaveCount(2);
    }

    // ─── Conditions ───────────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_ConditionFalse_SkipsStep()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {
                  "condition": {"type":"user_role","min_role":"moderator"},
                  "action": {"type":"stop"}
                }
              ]
            }
            """;
        // No user.role variable → defaults to viewer → condition false → skip
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        result.StepsSkipped.Should().Be(1);
        result.StepsExecuted.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_ConditionTrue_ExecutesStep()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {
                  "condition": {"type":"user_role","min_role":"moderator"},
                  "action": {"type":"stop"}
                }
              ]
            }
            """;
        PipelineRequest request = new()
        {
            BroadcasterId = TestChannel,
            TriggeredByUserId = "mod1",
            TriggeredByDisplayName = "Mod1",
            PipelineJson = json,
            MessageId = "m1",
            RawMessage = "",
            InitialVariables = { { "user.role", "moderator" } },
        };

        PipelineExecutionResult result = await engine.ExecuteAsync(request);

        result.StepsExecuted.Should().Be(1);
    }

    // ─── Cancellation ─────────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_AlreadyCancelled_ReturnsCancelled()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """{"steps":[{"action":{"type":"wait","milliseconds":5000}}]}""";

        using CancellationTokenSource cts = new();
        cts.Cancel();

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json), cts.Token);

        result.Outcome.Should().Be(PipelineOutcome.Cancelled);
    }

    // ─── Concurrency tracking ─────────────────────────────────────────────────

    [Fact]
    public void GetActiveCountForChannel_NoActivePipelines_ReturnsZero()
    {
        PipelineEngine engine = CreateEngine();
        engine.GetActiveCountForChannel(TestChannel).Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_AfterCompletion_DecrementsActiveCount()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """{"steps":[{"action":{"type":"stop"}}]}""";

        await engine.ExecuteAsync(BuildRequest(json));

        engine.GetActiveCountForChannel(TestChannel).Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_ExceedsConcurrencyLimit_ReturnsFailed()
    {
        PipelineEngine engine = CreateEngine();
        // The longest step the wait action allows: the five must still be running when the sixth arrives,
        // even on a loaded machine where a short wait has already ended (they are cancelled below).
        const string json = """{"steps":[{"action":{"type":"wait","milliseconds":30000}}]}""";

        // Start 5 long-running pipelines; each takes its slot before ExecuteAsync first yields
        List<CancellationTokenSource> ctsList =
        [
            .. Enumerable.Range(0, 5).Select(_ => new CancellationTokenSource()),
        ];
        Task<PipelineExecutionResult>[] longTasks =
        [
            .. ctsList.Select(cts =>
                engine.ExecuteAsync(BuildRequest(json, TestChannel), cts.Token)
            ),
        ];

        // 6th should fail
        PipelineExecutionResult overflow = await engine.ExecuteAsync(
            BuildRequest(json, TestChannel)
        );

        overflow.Outcome.Should().Be(PipelineOutcome.Failed);
        overflow.ErrorMessage.Should().NotBeNullOrEmpty();

        ctsList.ForEach(cts => cts.Cancel());
        try
        {
            await Task.WhenAll(longTasks).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        { /* expected cancellations */
        }
        ctsList.ForEach(cts => cts.Dispose());
    }

    // ─── Outcome threading (S008) ───────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_MiddleStepSendFails_ReturnsPartiallyFailed()
    {
        // A middle step that fails to send must break the run and report PartiallyFailed — never
        // Completed — and the third step must never run.
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), "first", Arg.Any<CancellationToken>()).Returns(true);
        chat.SendMessageAsync(Arg.Any<Guid>(), "second", Arg.Any<CancellationToken>())
            .Returns(false);
        chat.SendMessageAsync(Arg.Any<Guid>(), "third", Arg.Any<CancellationToken>()).Returns(true);

        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult((string)ci[0]));

        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext db =
            Substitute.For<NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext>();

        PipelineEngine engine = new(
            db,
            registry,
            [
                new NomNomzBot.Infrastructure.Chat.PipelineActions.SendMessageAction(
                    chat,
                    resolver,
                    NomNomzBot.Infrastructure.Tests.Chat.TestReplyDispatcher.OverProvider(chat)
                ),
            ],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );

        const string json = """
            {
              "steps": [
                {"action":{"type":"send_message","message":"first"}},
                {"action":{"type":"send_message","message":"second"}},
                {"action":{"type":"send_message","message":"third"}}
              ]
            }
            """;

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        result.StepsExecuted.Should().Be(1, "only the first step's send actually succeeded");
        result.StepLogs.Should().HaveCount(2, "the run breaks after the failing second step");
        result.StepLogs[1].Succeeded.Should().BeFalse();
        await chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), "third", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_StopAction_ReturnsStopped_NotCompleted()
    {
        // A deliberate stop is a distinct outcome from a plain finish — the command still did its work.
        PipelineEngine engine = CreateEngine();
        const string json = """{"steps":[{"action":{"type":"stop"}}]}""";

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        result.Outcome.Should().Be(PipelineOutcome.Stopped);
    }

    // ─── StopOnMatch ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_StopOnMatch_WithMatchedCondition_StopsAfterSuccessfulStep()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {"condition":{"type":"user_role","min_role":"moderator"},"action":{"type":"set_variable","name":"x","value":"1"},"stop_on_match":true},
                {"action":{"type":"set_variable","name":"y","value":"2"}}
              ]
            }
            """;
        PipelineRequest request = new()
        {
            BroadcasterId = TestChannel,
            TriggeredByUserId = "mod1",
            TriggeredByDisplayName = "Mod1",
            PipelineJson = json,
            MessageId = "m1",
            RawMessage = "",
            InitialVariables = { { "user.role", "moderator" } },
        };

        PipelineExecutionResult result = await engine.ExecuteAsync(request);

        result.StepsExecuted.Should().Be(1);
        result.Outcome.Should().Be(PipelineOutcome.Stopped);
    }

    /// <summary>Regression, 2026-10-18: the Raid command's step 0 carried stop_on_match with no
    /// condition, so the ending scene and chat lines never ran. Nothing matched, so nothing stops.</summary>
    [Fact]
    public async Task ExecuteAsync_StopOnMatch_WithoutCondition_RunsEveryStep()
    {
        PipelineEngine engine = CreateEngine();
        const string json = """
            {
              "steps": [
                {"action":{"type":"set_variable","name":"x","value":"1"},"stop_on_match":true},
                {"action":{"type":"set_variable","name":"y","value":"2"}},
                {"action":{"type":"set_variable","name":"z","value":"3"}}
              ]
            }
            """;

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(json));

        result.StepsExecuted.Should().Be(3);
        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }
}
