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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Sound;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// Proves the <c>play_tts</c> pipeline action (tts.md §6): it resolves the <c>text</c> template and hands the
/// utterance to the dispatch service, returning success on dispatch and surfacing the gate's reason on rejection.
/// A missing/empty text fails loudly instead of dispatching junk.
/// </summary>
public sealed class PlayTtsActionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Held_redemption_input_is_never_dispatched(bool segments)
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("dangerous words");
        PipelineExecutionContext context = Context();
        context.Variables["input"] = "dangerous words";
        context.Variables["input.held"] = "true";

        ActionDefinition definition = segments switch
        {
            true => Action(("segments", new[] { new { text = "{input}" } })),
            false => Action(("text", "{input}")),
        };
        ActionResult result = await action.ExecuteAsync(context, definition);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("held by AutoMod");
        dispatch.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Transformed_held_input_is_not_dispatched()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("DANGEROUS WORDS");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        15,
                        1000,
                        null
                    )
                )
            );
        PipelineExecutionContext context = Context();
        context.Variables["input"] = "dangerous words";
        context.Variables["input.held"] = "true";

        ActionResult result = await action.ExecuteAsync(
            context,
            Action(("text", "{transform.upper:{input}}"))
        );

        result.Succeeded.Should().BeFalse();
        dispatch.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Transformed_approved_input_is_dispatched()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("DANGEROUS WORDS");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        15,
                        1000,
                        null
                    )
                )
            );
        PipelineExecutionContext context = Context();
        context.Variables["input"] = "dangerous words";
        context.Variables["input.held"] = "false";

        await action.ExecuteAsync(context, Action(("text", "{transform.upper:{input}}")));

        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(request => request.Text == "DANGEROUS WORDS"),
                Arg.Any<CancellationToken>()
            );
    }

    private static readonly Guid Channel = Guid.Parse("019f2a00-1111-7000-8000-000000000001");

    private static PipelineExecutionContext Context(string? platform = null) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByPlatform = platform,
            TriggeredByUserId = "viewer-9",
            TriggeredByDisplayName = "viewer",
            MessageId = "m1",
            RawMessage = "!tts hi",
            CancellationToken = default,
        };

    private static ActionDefinition Action(params (string Key, object Value)[] p) =>
        new()
        {
            Type = "play_tts",
            Parameters = p.ToDictionary(
                x => x.Key,
                x => JsonSerializer.SerializeToElement(x.Value)
            ),
        };

    private static IOverlayAudioLane Lane() => new OverlayAudioLane(TimeProvider.System);

    private static (PlayTtsAction Action, ITtsDispatchService Dispatch) BuildWithSkipBotSetting(
        bool skipBotMessages
    )
    {
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult(call.Arg<string>()));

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
                        skipBotMessages,
                        false,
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

        ITtsDispatchService dispatch = Substitute.For<ITtsDispatchService>();
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());
        PlayTtsAction action = new(
            resolver,
            dispatch,
            Lane(),
            Substitute.For<IChannelRegistry>(),
            config: config
        );
        return (action, dispatch);
    }

    [Theory]
    [InlineData("twitch", false)]
    [InlineData("youtube", true)]
    [InlineData("kick", true)]
    public async Task A_pipeline_line_for_a_cheer_from_another_platform_is_marked_as_money(
        string provider,
        bool paidInMoney
    )
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(false);
        PipelineExecutionContext context = Context(provider);
        context.Variables["user.bits"] = "550";
        context.Variables["provider"] = provider;

        await action.ExecuteAsync(context, Action(("text", "thank you")));

        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.BitsAmount == 550 && r.PaidInMoney == paidInMoney),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Bot_line_is_skipped_without_dispatch_when_SkipBotMessages_is_on()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(true);

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hello chat"), ("as", "bot"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        result.Output.Should().Contain("skipped bot message");
        dispatch.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Bot_line_is_spoken_when_SkipBotMessages_is_off()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(false);

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hello chat"), ("as", "bot"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Speaker == TtsSpeaker.Bot),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_redemption_run_hands_its_redemption_to_the_dispatcher_and_leaves_the_immediate_refusal_to_the_run()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(false);
        PipelineExecutionContext redemptionRun = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "viewer-9",
            TriggeredByDisplayName = "viewer",
            MessageId = "m1",
            RawMessage = string.Empty,
            RedemptionId = "redemption-1",
            RewardId = "reward-1",
            CancellationToken = default,
        };

        ActionResult result = await action.ExecuteAsync(
            redemptionRun,
            Action(("text", "hello chat"), ("as", "viewer"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(request =>
                    request.Source == new TtsRequestSource("reward-1", "redemption-1", false)
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_chat_command_run_carries_no_redemption_to_the_dispatcher()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(false);

        await action.ExecuteAsync(Context(), Action(("text", "hello chat"), ("as", "viewer")));

        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(request => request.Source == null),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Viewer_line_is_always_spoken(bool skipBotMessages)
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithSkipBotSetting(
            skipBotMessages
        );

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hello chat"), ("as", "viewer"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Speaker == TtsSpeaker.Viewer),
                Arg.Any<CancellationToken>()
            );
    }

    private static (PlayTtsAction Action, ITtsDispatchService Dispatch) Build(string resolvedText)
    {
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(resolvedText));

        ITtsDispatchService dispatch = Substitute.For<ITtsDispatchService>();
        return (new(resolver, dispatch, Lane(), Substitute.For<IChannelRegistry>()), dispatch);
    }

    /// <summary>Resolver that returns a distinct value per input template, so text and voice can differ.</summary>
    private static (PlayTtsAction Action, ITtsDispatchService Dispatch) BuildWithTemplateMap(
        IReadOnlyDictionary<string, string> templateToResolved
    )
    {
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult(templateToResolved[ci.ArgAt<string>(0)]));

        ITtsDispatchService dispatch = Substitute.For<ITtsDispatchService>();
        return (new(resolver, dispatch, Lane(), Substitute.For<IChannelRegistry>()), dispatch);
    }

    [Fact]
    public async Task ExecuteAsync_ResolvesText_AndDispatchesIt()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("hello resolved");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        14,
                        900,
                        "https://bot.local/sounds/tts.mp3"
                    )
                )
            );

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "{{args}}")));

        result.Succeeded.Should().BeTrue();
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Text == "hello resolved"
                    && r.BroadcasterId == Channel
                    && r.RequestedByTwitchUserId == "viewer-9"
                    && r.SpokenNames != null
                    && r.SpokenNames.Contains("viewer")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_TheEmotesAnEventNamedReachTheRequestWithTheViewersName()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("Bamo hit 3 streams");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        14,
                        900,
                        null
                    )
                )
            );
        PipelineExecutionContext context = Context();
        context.Variables["message.emotes"] = "bamo16CatSmoke";

        await action.ExecuteAsync(context, Action(("text", "Bamo hit 3 streams")));

        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Emotes != null
                    && r.Emotes.Codes.SequenceEqual(new[] { "bamo16CatSmoke" })
                    && r.Emotes.OwnerLogin == "viewer"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_MissingText_FailsWithoutDispatch()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("unused");

        ActionResult result = await action.ExecuteAsync(Context(), Action());

        result.Succeeded.Should().BeFalse();
        await dispatch
            .DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_DispatchRejects_SurfacesTheReason()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("hello");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TtsDispatchOutcome>(
                    "TTS is disabled for this channel.",
                    "FEATURE_DISABLED"
                )
            );

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "{{args}}")));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("TTS is disabled for this channel.");
    }

    // S-TTS-TEMPLATED-VOICE worked example — the owner's own case: a watch-streak event response speaks its
    // message via play_tts, choosing the voice from a template too (e.g. the viewer's own assigned voice stored
    // in a pipeline variable), not a hardcoded id. Proves BOTH the resolved text AND the resolved voice reach the
    // dispatch call — the voice field is template-resolved exactly like text, not passed through raw.
    [Fact]
    public async Task ExecuteAsync_WatchStreakEventResponse_ResolvesTemplatedTextAndTemplatedVoice()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["{{user.name}}'s watch streak just hit {{streak.count}} days!"] =
                    "viewer-9's watch streak just hit 30 days!",
                ["{{user.voice}}"] = "en-US-AriaNeural",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "en-US-AriaNeural",
                        "edge",
                        41,
                        1800,
                        "https://bot.local/sounds/tts.mp3"
                    )
                )
            );

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(
                ("text", "{{user.name}}'s watch streak just hit {{streak.count}} days!"),
                ("voice", "{{user.voice}}")
            )
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Text == "viewer-9's watch streak just hit 30 days!"
                    && r.VoiceIdOverride == "en-US-AriaNeural"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_Block_list_forwards_named_provider_and_share()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["{{provider}}"] = "azure",
                ["{{share}}"] = "journal",
                ["voice"] = "voice",
                ["hello"] = "hello",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "voice",
                        "azure",
                        5,
                        500,
                        "audio"
                    )
                )
            );

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(
                ("segments", "[{\"text\":\"hello\",\"voice\":\"voice\"}]"),
                ("provider", "{{provider}}"),
                ("share", "{{share}}")
            )
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(request =>
                    request.ProviderOverride == "azure"
                    && request.BudgetShare == "journal"
                    && request.Segments != null
                    && request.Segments.Count == 1
                    && request.Segments[0].Text == "hello"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    // Unknown-voice honest failure (project truthful-data rule): the dispatch service's reject reason must
    // surface through the action unchanged — never swallowed, never reported as if a different voice spoke.
    [Fact]
    public async Task ExecuteAsync_TemplatedVoiceResolvesToUnknownVoice_SurfacesTheHonestRejection()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["{{args}}"] = "hello",
                ["{{user.voice}}"] = "not-a-real-voice",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TtsDispatchOutcome>(
                    "TTS voice 'not-a-real-voice' does not exist.",
                    "VALIDATION_FAILED"
                )
            );

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "{{args}}"), ("voice", "{{user.voice}}"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("TTS voice 'not-a-real-voice' does not exist.");
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.VoiceIdOverride == "not-a-real-voice"),
                Arg.Any<CancellationToken>()
            );
    }

    // S-REPLAY-TTS-PIPELINE-CORRELATION: a reward redemption's pipeline action chain runs with the
    // redemption's own ChannelEvent id on the execution context (RewardRedeemedHandler → PipelineRequest →
    // PipelineExecutionContext); play_tts must forward it into the dispatch request unchanged so the
    // eventual TtsUtteranceDispatchedEvent — and the RenderedAlertCapture it produces — can correlate back
    // to that redemption for Replay.
    [Fact]
    public async Task ExecuteAsync_ContextCarriesAChannelEventId_ForwardsItToTheDispatchRequest()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("hello resolved");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        14,
                        900,
                        "https://bot.local/sounds/tts.mp3"
                    )
                )
            );
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "viewer-9",
            TriggeredByDisplayName = "viewer",
            MessageId = "m1",
            RawMessage = string.Empty,
            ChannelEventId = "019f2a00-2222-7000-8000-000000000002",
            CancellationToken = default,
        };

        ActionResult result = await action.ExecuteAsync(ctx, Action(("text", "{{args}}")));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.ChannelEventId == "019f2a00-2222-7000-8000-000000000002"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>A standalone chat-command context (no triggering ChannelEvent) forwards null — never invented.</summary>
    [Fact]
    public async Task ExecuteAsync_ContextWithNoChannelEventId_ForwardsNull()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("hi");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        2,
                        400,
                        null
                    )
                )
            );

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "{{args}}")));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.ChannelEventId == null),
                Arg.Any<CancellationToken>()
            );
    }

    private static Task<ActionResult> RunAsAsync(
        string asValue,
        string resolvedChannelId,
        out ITtsDispatchService dispatch
    )
    {
        (PlayTtsAction action, ITtsDispatchService d) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["hello"] = "hello",
                [asValue] = asValue,
                ["{{channel.id}}"] = resolvedChannelId,
            }
        );
        d.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        5,
                        400,
                        null
                    )
                )
            );
        dispatch = d;
        return action.ExecuteAsync(Context(), Action(("text", "hello"), ("as", asValue)));
    }

    [Fact]
    public async Task ExecuteAsync_AsBroadcaster_SpeaksAsTheBroadcastersTwitchId_SoTheirSavedVoiceIsUsed()
    {
        ActionResult result = await RunAsAsync("broadcaster", "chan-77", out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RequestedByTwitchUserId == "chan-77"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_AsBroadcaster_WithNoResolvableChannelId_NamesNobody_SoTheChannelDefaultSpeaks()
    {
        ActionResult result = await RunAsAsync(
            "broadcaster",
            string.Empty,
            out ITtsDispatchService d
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RequestedByTwitchUserId == string.Empty),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("bot")]
    [InlineData("channel")]
    [InlineData("default")]
    public async Task ExecuteAsync_AsBotChannelOrDefault_StillSpeaksWithTheChannelDefault(
        string who
    )
    {
        ActionResult result = await RunAsAsync(who, "chan-77", out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RequestedByTwitchUserId == string.Empty),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("", TtsSpeaker.Bot)]
    [InlineData("bot", TtsSpeaker.Bot)]
    [InlineData("channel", TtsSpeaker.Bot)]
    [InlineData("default", TtsSpeaker.Bot)]
    [InlineData("viewer", TtsSpeaker.Viewer)]
    [InlineData("user", TtsSpeaker.Viewer)]
    [InlineData("trigger", TtsSpeaker.Viewer)]
    [InlineData("broadcaster", TtsSpeaker.Viewer)]
    [InlineData("some-platform-id", TtsSpeaker.Viewer)]
    public async Task ExecuteAsync_TheAsField_PicksWhoseVoiceReadsTheLine_BlankIsTheBot(
        string asValue,
        TtsSpeaker expected
    )
    {
        ActionResult result = await RunAsAsync(asValue, "chan-77", out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Speaker == expected),
                Arg.Any<CancellationToken>()
            );
    }

    private static async Task<TtsSpeakRequest> SpokenRequestAsync(
        string textTemplate,
        string? platform = null
    )
    {
        (PlayTtsAction action, ITtsDispatchService d) = Build("resolved words");
        TtsSpeakRequest? seen = null;
        d.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        5,
                        400,
                        null
                    )
                )
            );

        ActionResult result = await action.ExecuteAsync(
            Context(platform),
            Action(("text", textTemplate))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        return seen!;
    }

    [Theory]
    [InlineData("{input}")]
    [InlineData("Welcome to the stream, {user}!")]
    public async Task ExecuteAsync_TheRequestNamesThePlatformOfTheRunsViewer(string textTemplate)
    {
        TtsSpeakRequest fromKick = await SpokenRequestAsync(textTemplate, "kick");
        TtsSpeakRequest withoutPlatform = await SpokenRequestAsync(textTemplate);

        fromKick.RequesterPlatform.Should().Be("kick");
        withoutPlatform.RequesterPlatform.Should().Be("twitch");
    }

    [Theory]
    [InlineData("{input}")]
    [InlineData("{{input}}")]
    [InlineData("{{ message }}")]
    [InlineData("{args}")]
    [InlineData("{user.message}")]
    [InlineData("They said: {input}")]
    public async Task ExecuteAsync_BlankAs_WhenTheTextIsTheViewersOwnWords_SpeaksInTheViewersVoice(
        string textTemplate
    )
    {
        TtsSpeakRequest request = await SpokenRequestAsync(textTemplate);

        request.Speaker.Should().Be(TtsSpeaker.Viewer);
        request.RequestedByTwitchUserId.Should().Be("viewer-9");
    }

    [Theory]
    [InlineData("Welcome to the stream, {user}!")]
    [InlineData("hello")]
    [InlineData("{reward} was redeemed")]
    public async Task ExecuteAsync_BlankAs_WhenTheTextIsTheBotsOwnLine_StaysInTheBotsVoice(
        string textTemplate
    )
    {
        TtsSpeakRequest request = await SpokenRequestAsync(textTemplate);

        request.Speaker.Should().Be(TtsSpeaker.Bot);
    }

    [Fact]
    public async Task ExecuteAsync_ExplicitBotAs_StaysInTheBotsVoice_EvenForTheViewersWords()
    {
        (PlayTtsAction action, ITtsDispatchService d) = BuildWithTemplateMap(
            new Dictionary<string, string> { ["{input}"] = "hi", ["bot"] = "bot" }
        );
        d.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        5,
                        400,
                        null
                    )
                )
            );

        await action.ExecuteAsync(Context(), Action(("text", "{input}"), ("as", "bot")));

        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Speaker == TtsSpeaker.Bot),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_AsViewer_NamesTheTriggeringUser_SoTheirSavedVoiceReadsTheirWords()
    {
        ActionResult result = await RunAsAsync("viewer", "chan-77", out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Speaker == TtsSpeaker.Viewer && r.RequestedByTwitchUserId == "viewer-9"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    private static Task<ActionResult> RunWithRateAsync(
        object? rate,
        out ITtsDispatchService dispatch
    )
    {
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult(ci.ArgAt<string>(0)));
        ITtsDispatchService d = Substitute.For<ITtsDispatchService>();
        d.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        "v1",
                        "edge",
                        5,
                        400,
                        null
                    )
                )
            );
        dispatch = d;
        PlayTtsAction action = new(resolver, d, Lane(), Substitute.For<IChannelRegistry>());
        ActionDefinition definition = (rate is null) switch
        {
            true => Action(("text", "hello")),
            false => Action(("text", "hello"), ("rate", rate)),
        };
        return action.ExecuteAsync(Context(), definition);
    }

    [Theory]
    [InlineData("+30%", 30d)]
    [InlineData("30", 30d)]
    [InlineData("-25%", -25d)]
    [InlineData("-25.5", -25.5d)]
    [InlineData("0%", 0d)]
    public async Task ExecuteAsync_Rate_IsCarriedOntoTheDispatchRequest(
        string rate,
        double expected
    )
    {
        ActionResult result = await RunWithRateAsync(rate, out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RatePercent == expected),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_RateGivenAsJsonNumber_IsCarriedOntoTheDispatchRequest()
    {
        ActionResult result = await RunWithRateAsync(30, out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RatePercent == 30d),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("+300%", 50d)]
    [InlineData("-90", -50d)]
    public async Task ExecuteAsync_RateOutOfRange_IsClampedToPlusMinusFifty(
        string rate,
        double expected
    )
    {
        ActionResult result = await RunWithRateAsync(rate, out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RatePercent == expected),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public async Task ExecuteAsync_RateNotANumber_FailsWithoutDispatch(string rate)
    {
        ActionResult result = await RunWithRateAsync(rate, out ITtsDispatchService d);

        result.Succeeded.Should().BeFalse();
        await d.DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_NoRate_LeavesTheProviderDefaultRate()
    {
        ActionResult result = await RunWithRateAsync(null, out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RatePercent == null),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Fields_ListTheRateField()
    {
        PlayTtsAction action = new(
            Substitute.For<ITemplateResolver>(),
            Substitute.For<ITtsDispatchService>(),
            Lane(),
            Substitute.For<IChannelRegistry>()
        );

        action.Fields.Should().Contain(f => f.Name == "rate" && f.Templated && !f.Required);
    }

    [Theory]
    [InlineData("user", true)]
    [InlineData("broadcaster", false)]
    public async Task ExecuteAsync_OnlyAViewersLine_MayGetAnAssignedVoice(
        string asValue,
        bool expectedAssign
    )
    {
        ActionResult result = await RunAsAsync(asValue, "chan-77", out ITtsDispatchService d);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await d.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.AssignVoiceIfMissing == expectedAssign),
                Arg.Any<CancellationToken>()
            );
    }

    private static Result<TtsDispatchOutcome> Outcome() =>
        Result.Success(
            new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v1", "edge", 20, 900, "u")
        );

    [Fact]
    public async Task ExecuteAsync_Segments_DispatchesOneRequestCarryingAllSegments()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["Welcome {{user}}"] = "Welcome Bob",
                ["{{intro.voice}}"] = "en-US-GuyNeural",
                ["and you"] = "and you",
                ["Cheerful"] = "Cheerful",
                ["cardinal"] = "cardinal",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(
                (
                    "segments",
                    new object[]
                    {
                        new
                        {
                            text = "Welcome {{user}}",
                            voice = "{{intro.voice}}",
                            rate = -20,
                            pitch = 10,
                            style = "Cheerful",
                            sayAs = "cardinal",
                            breakAfterMs = 600,
                        },
                        new { text = "and you" },
                    }
                )
            )
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Segments != null
                    && r.Segments.Count == 2
                    && r.Segments[0]
                        == new TtsSpeakSegment(
                            "Welcome Bob",
                            "en-US-GuyNeural",
                            -20,
                            10,
                            600,
                            null,
                            null,
                            null,
                            false,
                            "cheerful",
                            "cardinal"
                        )
                    && r.Segments[1] == new TtsSpeakSegment("and you", null, null, null, 0)
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_RejectsUnsupportedStyleBeforeDispatch()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("resolved");

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("segments", "[{\"text\":\"hello\",\"style\":\"sarcastic\"}]"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("unsupported 'style'");
        await dispatch
            .DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, "viewer says hello there")]
    [InlineData(false, "hello there")]
    public async Task ExecuteAsync_ReadUsernames_DecidesWhetherTheNameOpensTheChatLine(
        bool readUsernames,
        string expectedText
    )
    {
        (PlayTtsAction _, ITtsDispatchService dispatch) = Build("hello there");
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult("hello there"));
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());
        TtsConfigDto dto = new(
            IsEnabled: true,
            Mode: "auto",
            DefaultProvider: "azure",
            DefaultVoiceId: null,
            MaxCharacters: 200,
            MinPermission: "everyone",
            SkipBotMessages: true,
            ReadUsernames: readUsernames,
            ProfanityCensorEnabled: false,
            ModApprovalRequired: false,
            MinBitsToTts: null,
            ViewerVoiceSelfServiceEnabled: true,
            HasAzureByokKey: false,
            HasElevenLabsByokKey: false,
            AzureRegion: null,
            FollowsPlatformDefaultVoice: false,
            CooldownSeconds: 0,
            ProviderBudgets: null,
            FallbackProviders: null
        );
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success(dto)));
        PlayTtsAction action = new(
            resolver,
            dispatch,
            Lane(),
            Substitute.For<IChannelRegistry>(),
            config: config
        );

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "{message}")));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.Text == expectedText),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_SegmentsGivenAsJsonText_AreParsedLikeAnArray()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("resolved");
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("segments", "[{\"text\":\"a\",\"breakAfterMs\":300},{\"text\":\"b\"}]"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Segments != null && r.Segments.Count == 2 && r.Segments[0].BreakAfterMs == 300
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_Blocks_CarryVolumeStressAndPauses_AndAPauseBlockAddsToTheBlockBeforeIt()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["a"] = "a",
                ["b"] = "b",
                ["c"] = "c",
                ["{v.volume}"] = "+20%",
                ["{v.stress}"] = "true",
                ["{v.pause}"] = "320",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(
                (
                    "segments",
                    "[{\"pause\":900},"
                        + "{\"text\":\"a\",\"volume\":\"{v.volume}\",\"stress\":true,\"breakAfterMs\":\"{v.pause}\"},"
                        + "{\"pause\":200},{\"text\":\"b\",\"stress\":\"{v.stress}\"},{\"text\":\"c\"}]"
                )
            )
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Segments != null
                    && r.Segments.Count == 3
                    && r.Segments[0].VolumePercent == 20
                    && r.Segments[0].Stressed
                    && r.Segments[0].BreakAfterMs == 520
                    && r.Segments[1].VolumePercent == null
                    && r.Segments[1].Stressed
                    && !r.Segments[2].Stressed
                ),
                Arg.Any<CancellationToken>()
            );
    }

    // A program hands its own block list over in one variable. The words in it are data: a template inside
    // them is spoken as written, never resolved a second time.
    [Fact]
    public async Task Declared_list_input_reaches_speech_as_twelve_ordered_blocks()
    {
        PipelineInputDefinition definition = new("blocks", "list", true, null, "Speech blocks");
        object[] blocks = Enumerable
            .Range(1, 12)
            .Select(index => (object)new { text = $"block {index}" })
            .ToArray();
        Result<Dictionary<string, string>> bound = PipelineInputs.Bind(
            [definition],
            new Dictionary<string, JsonElement>
            {
                ["blocks"] = JsonSerializer.SerializeToElement(blocks),
            }
        );
        bound.IsSuccess.Should().BeTrue(bound.ErrorMessage);
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string> { ["{blocks}"] = bound.Value["blocks"] }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("segments", "{blocks}"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(request =>
                    request.Segments != null
                    && request.Segments.Count == 12
                    && request.Segments[0].Text == "block 1"
                    && request.Segments[11].Text == "block 12"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_AWholeBlockListFromOneVariable_IsUsedAsItIs()
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = BuildWithTemplateMap(
            new Dictionary<string, string>
            {
                ["{perform.blocks}"] =
                    "[{\"text\":\"{user.name} said hi\",\"voice\":\"en-US-AnaNeural\",\"stress\":true},"
                    + "{\"pause\":400},{\"text\":\"b\",\"rate\":-12}]",
            }
        );
        dispatch
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Outcome());

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("segments", "{perform.blocks}"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await dispatch
            .Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Segments != null
                    && r.Segments.Count == 2
                    && r.Segments[0].Text == "{user.name} said hi"
                    && r.Segments[0].VoiceId == "en-US-AnaNeural"
                    && r.Segments[0].Stressed
                    && r.Segments[0].BreakAfterMs == 400
                    && r.Segments[1].RatePercent == -12
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("[{\"voice\":\"v\"}]")]
    public async Task ExecuteAsync_BadSegments_FailsWithoutDispatch(string segments)
    {
        (PlayTtsAction action, ITtsDispatchService dispatch) = Build("resolved");

        ActionResult result = await action.ExecuteAsync(Context(), Action(("segments", segments)));

        result.Succeeded.Should().BeFalse();
        await dispatch
            .DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }
}
