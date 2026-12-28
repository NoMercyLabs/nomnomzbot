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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Chat.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Sound;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// A line that should be spoken is spoken, and a line that can cost the channel its account is not: replies with
/// "Read it aloud" under every channel setting, the fallback order without a saved budget, and the speech check
/// on what the pronunciation rules made of the text.
/// </summary>
public sealed partial class TtsDispatchServiceTests
{
    // ── Read it aloud: the real engine, play_tts step and dispatch service ──

    /// <summary>The real pipeline engine with the real chat and speech steps, over the harness' dispatch service.</summary>
    private static PipelineEngine EngineOver(Harness harness)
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
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        return new(
            Substitute.For<IApplicationDbContext>(),
            registry,
            [
                new SendMessageAction(chat, resolver, TestReplyDispatcher.OverProvider(chat)),
                new PlayTtsAction(
                    resolver,
                    harness.Service,
                    new OverlayAudioLane(harness.Clock),
                    registry,
                    harness.Clock,
                    harness.Config
                ),
            ],
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            harness.Clock
        );
    }

    /// <summary>A text command's reply goes through <see cref="ReplyTtsPipeline"/>.</summary>
    private static Task SpeakTextReplyAsync(Harness harness) =>
        ReplyTtsPipeline.QueueAsync(
            EngineOver(harness),
            Tenant,
            Viewer,
            "Viewer",
            "twitch",
            "hello chat",
            CancellationToken.None
        );

    /// <summary>A pipeline command's chat step speaks its own line when "Read it aloud" is on.</summary>
    private static Task SpeakPipelineReplyAsync(Harness harness) =>
        EngineOver(harness)
            .ExecuteAsync(
                new PipelineRequest
                {
                    BroadcasterId = Tenant,
                    TriggeredByUserId = Viewer,
                    TriggeredByDisplayName = "Viewer",
                    PipelineJson =
                        """{"steps":[{"action":{"type":"send_message","message":"hello chat"}}]}""",
                    SpeakWithTts = true,
                }
            );

    private static Task SpeakReplyAsync(Harness harness, bool pipelineCommand) =>
        pipelineCommand switch
        {
            true => SpeakPipelineReplyAsync(harness),
            false => SpeakTextReplyAsync(harness),
        };

    private static async Task AssertReplySpokenAsync(Harness harness)
    {
        TtsUsageRecord spoken = await harness.Db.TtsUsageRecords.SingleAsync();
        spoken.Failed.Should().BeFalse();
        spoken.Text.Should().Be("hello chat");
        await harness
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(published =>
                    published.Text == "hello chat" && published.VoiceId == "default-voice"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_set_to_read_aloud_is_spoken_while_bot_messages_are_skipped(
        bool pipelineCommand
    )
    {
        Harness harness = Build(skipBotMessages: true);

        await SpeakReplyAsync(harness, pipelineCommand);

        await AssertReplySpokenAsync(harness);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_set_to_read_aloud_is_spoken_when_viewers_need_a_higher_role(
        bool pipelineCommand
    )
    {
        Harness harness = Build(minPermission: "moderators");

        await SpeakReplyAsync(harness, pipelineCommand);

        await AssertReplySpokenAsync(harness);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_set_to_read_aloud_is_spoken_when_viewers_need_bits(
        bool pipelineCommand
    )
    {
        Harness harness = Build(minBitsToTts: 100);

        await SpeakReplyAsync(harness, pipelineCommand);

        await AssertReplySpokenAsync(harness);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_set_to_read_aloud_stays_silent_while_tts_is_off(bool pipelineCommand)
    {
        Harness harness = Build(enabled: false);

        await SpeakReplyAsync(harness, pipelineCommand);

        (await harness.Db.TtsUsageRecords.AnyAsync()).Should().BeFalse();
    }

    // ── Fallback order without a saved budget ──

    private static void SharedVoicesAreDown(Harness harness) =>
        harness
            .Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<TtsResult>>(_ => throw new InvalidOperationException("down"));

    private static void SharedVoicesReturnNoAudio(Harness harness) =>
        harness
            .Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new TtsResult([], 0, "default-voice", "edge"));

    private static void Offer(Harness harness, string name, ITtsProvider provider) =>
        harness
            .ByokProviders.CreateForChannelAsync(Tenant, name, Arg.Any<CancellationToken>())
            .Returns(Result.Success(provider));

    private static ITtsProvider BrokenProvider(string name)
    {
        ITtsProvider provider = Provider(name);
        provider
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<TtsSynthesisResult>>(_ => throw new InvalidOperationException("down"));
        return provider;
    }

    private static async Task AssertSpokenByFallbackAsync(
        Harness harness,
        Result<TtsDispatchOutcome> result,
        string provider
    )
    {
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be(provider);
        TtsUsageRecord spoken = await harness.Db.TtsUsageRecords.SingleAsync(row => !row.Failed);
        spoken.Provider.Should().Be(provider);
        spoken.FallbackReason.Should().Be("provider_failure");
        await harness
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(published => published.Provider == provider),
                Arg.Any<CancellationToken>()
            );
        await harness
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceRejectedEvent>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_a_budget_a_failing_provider_hands_the_line_to_the_next_one(
        bool throws
    )
    {
        Harness harness = Build(defaultProvider: "edge", fallbackProviders: ["azure"]);
        if (throws)
            SharedVoicesAreDown(harness);
        else
            SharedVoicesReturnNoAudio(harness);
        Offer(harness, "azure", Provider("azure"));

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(Speak("hello"));

        await AssertSpokenByFallbackAsync(harness, result, "azure");
        (await harness.Db.TtsUsageRecords.SingleAsync(row => row.Failed))
            .Provider.Should()
            .Be("edge");
    }

    [Fact]
    public async Task Without_a_budget_a_provider_whose_key_does_not_work_hands_the_line_on()
    {
        Harness harness = Build(
            mode: "byok",
            defaultProvider: "azure",
            fallbackProviders: ["edge"]
        );
        harness
            .ByokProviders.CreateForChannelAsync(Tenant, "azure", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ITtsProvider>("The key does not work.", "KEY_DESTROYED"));
        Offer(harness, "edge", Provider("edge"));

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(Speak("hello"));

        await AssertSpokenByFallbackAsync(harness, result, "edge");
    }

    [Fact]
    public async Task Without_a_budget_the_fallback_providers_are_tried_in_the_set_order()
    {
        Harness harness = Build(
            mode: "byok",
            defaultProvider: "azure",
            fallbackProviders: ["elevenlabs", "edge"]
        );
        harness.Db.TtsVoices.Add(CatalogueVoice("default-voice", "en-US", provider: "azure"));
        harness.Db.TtsVoices.Add(CatalogueVoice("eleven-voice", "en-US", provider: "elevenlabs"));
        await harness.Db.SaveChangesAsync();
        List<string> tried = [];
        harness
            .ByokProviders.CreateForChannelAsync(
                Tenant,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string name = call.ArgAt<string>(1);
                tried.Add(name);
                return Result.Success(
                    name switch
                    {
                        "edge" => Provider(name),
                        _ => BrokenProvider(name),
                    }
                );
            });

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(Speak("hello"));

        await AssertSpokenByFallbackAsync(harness, result, "edge");
        tried.Should().Equal("azure", "elevenlabs", "edge");
    }

    [Fact]
    public async Task Without_a_budget_a_line_no_provider_can_speak_is_refused_once()
    {
        Harness harness = Build(defaultProvider: "edge", fallbackProviders: ["azure"]);
        SharedVoicesAreDown(harness);
        Offer(harness, "azure", BrokenProvider("azure"));

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        (
            await harness
                .Db.TtsUsageRecords.Where(row => row.Failed)
                .Select(row => row.Provider)
                .ToListAsync()
        )
            .Should()
            .BeEquivalentTo("edge", "azure");
        (await harness.Db.TtsUsageRecords.AnyAsync(row => !row.Failed)).Should().BeFalse();
        await harness
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(published =>
                    published.Reason == "synthesis_failed"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    // ── The speech check reads what is really spoken ──

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pronunciation_rule_never_turns_a_clean_line_into_banned_speech(
        bool inSegments
    )
    {
        Harness harness = Build();
        harness.Db.TtsLexiconEntries.Add(
            new()
            {
                BroadcasterId = Tenant,
                Phrase = "JD",
                Replacement = "n1gger",
                MatchKind = "word",
            }
        );
        await harness.Db.SaveChangesAsync();
        TtsSpeakRequest request = inSegments switch
        {
            true => Speak("hi JD") with { Segments = [new("hi"), new("JD")] },
            false => Speak("hi JD"),
        };

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(request);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("can get the channel banned");
        harness
            .Tts.ReceivedCalls()
            .Select(call => call.GetMethodInfo().Name)
            .Should()
            .NotContain(name => name.StartsWith("Synthesize"));
        (await harness.Db.TtsUsageRecords.AnyAsync()).Should().BeFalse();
        await harness
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(published =>
                    published.Reason == "bannable_speech"
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
