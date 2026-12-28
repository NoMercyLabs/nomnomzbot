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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Tts;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// Proves the <c>tts_synthesize</c> pipeline action: it resolves the <c>text</c> template, synthesizes
/// audio without touching the gate/censor/ledger pipeline, stores the clip, and exposes
/// <c>{{tts.audioUrl}}</c>/<c>{{tts.durationMs}}</c>/<c>{{tts.voiceId}}</c> to later steps. Every failure
/// path (no text, no voice configured, empty synth, store failure, URL failure) must fail loudly without
/// partial variable writes.
/// </summary>
public sealed class TtsSynthesizeActionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Synthesis_excludes_transformed_held_input_and_accepts_approved_input(
        bool held
    )
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("DANGEROUS WORDS");
        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync(Arg.Any<string>(), "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([1], 100, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clip"));
        store
            .GetPlaybackUrlAsync("clip", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/clip"));
        PipelineExecutionContext ctx = Context();
        ctx.Variables["input"] = "dangerous words";
        ctx.Variables["input.held"] = held ? "true" : "false";

        ActionResult result = await action.ExecuteAsync(
            ctx,
            Action(("text", "{{transform.upper:{input}}}"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().Be(!held);
        if (held)
            tts.ReceivedCalls().Should().BeEmpty();
        else
            await tts.Received(1)
                .SynthesizeAsync("DANGEROUS WORDS", "en-US-Guy", ct: Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("hi n1gger", null)]
    [InlineData("hi JD", "hi n1gger")]
    public async Task Banned_speech_makes_no_audio_and_the_step_says_why(
        string text,
        string? pronounced
    )
    {
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(true);
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build(text, presence, overlay, pronounce: spoken => pronounced ?? spoken);
        MockVoiceExists(config, "en-US-Guy");
        PipelineExecutionContext context = Context();

        ActionResult result = await action.ExecuteAsync(
            context,
            Action(("text", text), ("voice", "en-US-Guy"), ("play_on_audio", true))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("can get the channel banned");
        tts.ReceivedCalls().Should().BeEmpty();
        store.ReceivedCalls().Should().BeEmpty();
        overlay.ReceivedCalls().Should().BeEmpty();
        context.Variables.Should().NotContainKey("tts.audioUrl");
    }

    private static readonly Guid Channel = Guid.Parse("019f2a00-2222-7000-8000-000000000002");

    private static PipelineExecutionContext Context() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "streamer-1",
            TriggeredByDisplayName = "streamer",
            MessageId = "m1",
            RawMessage = "!bsod",
            CancellationToken = default,
        };

    private static ActionDefinition Action(params (string Key, object Value)[] p) =>
        new()
        {
            Type = "tts_synthesize",
            Parameters = p.ToDictionary(
                x => x.Key,
                x => JsonSerializer.SerializeToElement(x.Value)
            ),
        };

    private static (
        TtsSynthesizeAction Action,
        ITtsService Tts,
        ITtsConfigService Config,
        ISoundClipStore Store
    ) Build(
        string resolvedText,
        IOverlayPresenceRegistry? presence = null,
        ISoundClipOverlayNotifier? overlay = null,
        IChannelAudioMixService? mix = null,
        TimeProvider? clock = null,
        Func<string, string>? pronounce = null
    )
    {
        // Only a `{{...}}` template resolves to resolvedText — a literal (e.g. an explicit voice id with no
        // braces) passes through unchanged, matching the real resolver's behavior for plain strings.
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Task.FromResult(
                    ci.ArgAt<string>(0).Contains("{{") ? resolvedText : ci.ArgAt<string>(0)
                )
            );

        ITtsService tts = Substitute.For<ITtsService>();
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        ISoundClipStore store = Substitute.For<ISoundClipStore>();
        ITtsLexiconService lexicon = Substitute.For<ITtsLexiconService>();
        lexicon
            .PronounceAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                string text = call.ArgAt<string>(1);
                return Task.FromResult(new TtsPronouncedText(pronounce?.Invoke(text) ?? text, []));
            });

        return (
            new(
                resolver,
                tts,
                config,
                store,
                lexicon,
                new SpokenNameFormatter(),
                presence ?? Substitute.For<IOverlayPresenceRegistry>(),
                overlay ?? Substitute.For<ISoundClipOverlayNotifier>(),
                mix ?? Substitute.For<IChannelAudioMixService>(),
                Substitute.For<IChannelRegistry>(),
                clock ?? new FakeTimeProvider()
            ),
            tts,
            config,
            store
        );
    }

    /// <summary>Makes the catalogue search report <paramref name="voiceId"/> as a known voice (case-insensitive).</summary>
    private static void MockVoiceExists(ITtsConfigService config, string voiceId) =>
        config
            .SearchVoicesAsync(Arg.Any<TtsVoiceQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new PagedList<TtsVoiceDto>(
                        [
                            new(
                                voiceId,
                                voiceId,
                                voiceId,
                                "en-US",
                                "Male",
                                "azure",
                                false,
                                null,
                                null,
                                [],
                                [],
                                null,
                                null
                            ),
                        ],
                        1,
                        200,
                        1
                    )
                )
            );

    private static TtsConfigDto DefaultConfig(string? defaultVoiceId) =>
        new(
            IsEnabled: true,
            Mode: "auto",
            DefaultProvider: "azure",
            DefaultVoiceId: defaultVoiceId,
            MaxCharacters: 200,
            MinPermission: "everyone",
            SkipBotMessages: true,
            ReadUsernames: true,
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

    [Fact]
    public async Task ExecuteAsync_FormatsKnownViewerNameBeforeSynthesis()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("welcome L33tH4x0r");
        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync(Arg.Any<string>(), "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([1], 100, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clip"));
        store
            .GetPlaybackUrlAsync("clip", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/clip"));
        PipelineExecutionContext ctx = Context();
        ctx.Variables["user.displayname"] = "L33tH4x0r";

        ActionResult result = await action.ExecuteAsync(
            ctx,
            Action(("text", "{{user.displayname}}"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeTrue();
        await tts.Received(1)
            .SynthesizeAsync("welcome Leet Hacker", "en-US-Guy", ct: Arg.Any<CancellationToken>());
    }

    private static void StoreClip(ITtsService tts, ISoundClipStore store, int durationMs)
    {
        tts.SynthesizeAsync(
                "Your PC ran into a problem.",
                "en-US-Guy",
                ct: Arg.Any<CancellationToken>()
            )
            .Returns(new TtsResult([1, 2], durationMs, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/tts-bsod.mp3"));
        store
            .GetPlaybackUrlAsync("clips/tts-bsod.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/tts-bsod.mp3"));
    }

    [Fact]
    public async Task ExecuteAsync_PlayOnAudio_TtsSourceConnected_SendsClipToTheTtsPageOnly()
    {
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(true);
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        IChannelAudioMixService mix = Substitute.For<IChannelAudioMixService>();
        mix.GetAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ChannelAudioMixDto(MasterVolume: 50, TtsVolume: 80)));
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("Your PC ran into a problem.", presence, overlay, mix);
        MockVoiceExists(config, "en-US-Guy");
        StoreClip(tts, store, 4200);

        PipelineExecutionContext ctx = Context();
        ActionResult result = await action.ExecuteAsync(
            ctx,
            Action(
                ("text", "Your PC ran into a problem."),
                ("voice", "en-US-Guy"),
                ("play_on_audio", true)
            )
        );

        result.Succeeded.Should().BeTrue();
        ctx.Variables["tts.durationMs"].Should().Be("4200");
        await overlay
            .Received(1)
            .PlayTtsAsync(
                Channel,
                Arg.Is<SoundPlaybackDto>(p =>
                    p.PlaybackUrl == "https://bot.local/sounds/tts-bsod.mp3"
                    && p.DurationMs == 4200
                    && p.Volume == 40
                ),
                Arg.Any<CancellationToken>()
            );
        await overlay.DidNotReceiveWithAnyArgs().PlaySoundAsync(default, default!);
    }

    [Fact]
    public async Task ExecuteAsync_PlayOnAudio_OnlyAnAudioSource_FailsAndPlaysNothing()
    {
        FakeTimeProvider clock = new();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsAudioSourceConnected(Channel).Returns(true);
        presence.IsTtsSourceConnected(Channel).Returns(false);
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("Your PC ran into a problem.", presence, overlay, clock: clock);
        MockVoiceExists(config, "en-US-Guy");
        StoreClip(tts, store, 4200);

        PipelineExecutionContext ctx = Context();
        Task<ActionResult> run = action.ExecuteAsync(
            ctx,
            Action(
                ("text", "Your PC ran into a problem."),
                ("voice", "en-US-Guy"),
                ("play_on_audio", true)
            )
        );
        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromMinutes(3));
        ActionResult result = await run;

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("TTS Caption");
        ctx.Variables.ContainsKey("tts.audioUrl").Should().BeFalse();
        await overlay.DidNotReceiveWithAnyArgs().PlaySoundAsync(default, default!);
        await overlay.DidNotReceiveWithAnyArgs().PlayTtsAsync(default, default!);
    }

    [Fact]
    public async Task ExecuteAsync_PlayOnAudio_NoTtsSource_HoldsTheLineForTwoMinutesBeforeFailing()
    {
        FakeTimeProvider clock = new();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(false);
        (TtsSynthesizeAction action, _, _, _) = Build("Hello.", presence, clock: clock);

        Task<ActionResult> run = action.ExecuteAsync(
            Context(),
            Action(("text", "Hello."), ("voice", "en-US-Guy"), ("play_on_audio", true))
        );
        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(110));

        run.IsCompleted.Should().BeFalse("the paid line is held while the wait runs");

        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(20));
        ActionResult result = await run;
        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("TTS Caption");
    }

    [Fact]
    public async Task ExecuteAsync_PlayOnAudio_NoTtsSource_HoldsTwoMinutesOnAClockThatCountsNanoseconds()
    {
        NanosecondClock clock = new();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(false);
        (TtsSynthesizeAction action, _, _, _) = Build("Hello.", presence, clock: clock);

        Task<ActionResult> run = action.ExecuteAsync(
            Context(),
            Action(("text", "Hello."), ("voice", "en-US-Guy"), ("play_on_audio", true))
        );
        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(110));

        run.IsCompleted.Should().BeFalse("the wait is two minutes on every clock resolution");

        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(20));
        ActionResult result = await run;
        result.Succeeded.Should().BeFalse();
    }

    /// <summary>A fake clock whose timestamp counts nanoseconds, like the clock of a Linux host.</summary>
    private sealed class NanosecondClock : FakeTimeProvider
    {
        public override long TimestampFrequency => 1_000_000_000;

        public override long GetTimestamp() => base.GetTimestamp() * 100;
    }

    [Fact]
    public async Task ExecuteAsync_PlayOnAudio_TtsPageOpensDuringTheWait_PlaysTheHeldLine()
    {
        FakeTimeProvider clock = new();
        bool open = false;
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(_ => open);
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        IChannelAudioMixService mix = Substitute.For<IChannelAudioMixService>();
        mix.GetAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ChannelAudioMixDto(MasterVolume: 50, TtsVolume: 80)));
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("Hello.", presence, overlay, mix, clock);
        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync("Hello.", "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([1, 2], 1500, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/held.mp3"));
        store
            .GetPlaybackUrlAsync("clips/held.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/held.mp3"));

        Task<ActionResult> run = action.ExecuteAsync(
            Context(),
            Action(("text", "Hello."), ("voice", "en-US-Guy"), ("play_on_audio", true))
        );
        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(30));
        run.IsCompleted.Should().BeFalse();
        await tts.DidNotReceiveWithAnyArgs().SynthesizeAsync(default!, default!);

        open = true;
        await AdvanceUntilDoneAsync(clock, run, TimeSpan.FromSeconds(30));
        ActionResult result = await run;

        result.Succeeded.Should().BeTrue();
        await overlay
            .Received(1)
            .PlayTtsAsync(
                Channel,
                Arg.Is<SoundPlaybackDto>(p => p.PlaybackUrl == "https://bot.local/sounds/held.mp3"),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>Moves the fake clock in one second steps until the run ends or the span is used up.</summary>
    private static async Task AdvanceUntilDoneAsync(FakeTimeProvider clock, Task run, TimeSpan span)
    {
        for (int second = 0; second < (int)span.TotalSeconds && !run.IsCompleted; second++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1);
        }
    }

    [Fact]
    public async Task ExecuteAsync_WithoutPlayOnAudio_NeverTouchesTheAudioBus()
    {
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("Your PC ran into a problem.", overlay: overlay);
        MockVoiceExists(config, "en-US-Guy");
        StoreClip(tts, store, 4200);

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "Your PC ran into a problem."), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeTrue();
        await overlay.DidNotReceiveWithAnyArgs().PlaySoundAsync(default, default!);
    }

    [Fact]
    public async Task ExecuteAsync_ExplicitVoice_SynthesizesStoresAndExposesVariables()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("BSOD detected, rebooting.");

        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync(
                "BSOD detected, rebooting.",
                "en-US-Guy",
                ct: Arg.Any<CancellationToken>()
            )
            .Returns(new TtsResult([1, 2, 3], 4200, "en-US-Guy", "azure"));

        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/tts-abc.mp3"));
        store
            .GetPlaybackUrlAsync("clips/tts-abc.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/tts-abc.mp3"));

        PipelineExecutionContext ctx = Context();
        ActionResult result = await action.ExecuteAsync(
            ctx,
            Action(("text", "{{args}}"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeTrue();
        ctx.Variables["tts.audioUrl"].Should().Be("https://bot.local/sounds/tts-abc.mp3");
        ctx.Variables["tts.durationMs"].Should().Be("4200");
        ctx.Variables["tts.voiceId"].Should().Be("en-US-Guy");
        await config.DidNotReceive().GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_RateAndPitch_ReachTheProviderAsNumbers()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("Your PC ran into a problem.");

        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync(
                "Your PC ran into a problem.",
                "en-US-Guy",
                -40,
                -10,
                Arg.Any<CancellationToken>()
            )
            .Returns(new TtsResult([1, 2], 2600, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/tts-rate.mp3"));
        store
            .GetPlaybackUrlAsync("clips/tts-rate.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/tts-rate.mp3"));

        PipelineExecutionContext ctx = Context();
        // A widget passes numbers; a pipeline step's text box passes the same value as a string.
        ActionResult result = await action.ExecuteAsync(
            ctx,
            Action(
                ("text", "Your PC ran into a problem."),
                ("voice", "en-US-Guy"),
                ("rate", -40),
                ("pitch", "-10")
            )
        );

        result.Succeeded.Should().BeTrue();
        ctx.Variables["tts.durationMs"].Should().Be("2600");
        await tts.Received(1)
            .SynthesizeAsync(
                "Your PC ran into a problem.",
                "en-US-Guy",
                -40,
                -10,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_NoVoiceParam_FallsBackToChannelDefaultVoice()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("hi there");

        config
            .GetConfigAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(DefaultConfig("nl-NL-Colette")));
        tts.SynthesizeAsync("hi there", "nl-NL-Colette", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([9], 900, "nl-NL-Colette", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/tts-xyz.mp3"));
        store
            .GetPlaybackUrlAsync("clips/tts-xyz.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/tts-xyz.mp3"));

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "hi there")));

        result.Succeeded.Should().BeTrue();
        await tts.Received(1)
            .SynthesizeAsync("hi there", "nl-NL-Colette", ct: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_MissingText_FailsWithoutSynthesizing()
    {
        (TtsSynthesizeAction action, ITtsService tts, _, _) = Build("unused");

        ActionResult result = await action.ExecuteAsync(Context(), Action());

        result.Succeeded.Should().BeFalse();
        await tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                ct: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_NoVoiceConfigured_FailsWithoutSynthesizing()
    {
        (TtsSynthesizeAction action, ITtsService tts, ITtsConfigService config, _) = Build(
            "hi there"
        );

        config
            .GetConfigAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(DefaultConfig(defaultVoiceId: null)));

        ActionResult result = await action.ExecuteAsync(Context(), Action(("text", "hi there")));

        result.Succeeded.Should().BeFalse();
        await tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                ct: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_ProviderReturnsNoAudio_FailsWithoutStoring()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("hi there");

        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync("hi there", "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([], 0, "en-US-Guy", "azure"));

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hi there"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeFalse();
        await store
            .DidNotReceive()
            .PutAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_StoreFails_SurfacesTheReason()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("hi there");

        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync("hi there", "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([1], 500, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<string>("disk full"));

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hi there"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("disk full");
    }

    [Fact]
    public async Task ExecuteAsync_PlaybackUrlResolutionFails_SurfacesTheReason()
    {
        (
            TtsSynthesizeAction action,
            ITtsService tts,
            ITtsConfigService config,
            ISoundClipStore store
        ) = Build("hi there");

        MockVoiceExists(config, "en-US-Guy");
        tts.SynthesizeAsync("hi there", "en-US-Guy", ct: Arg.Any<CancellationToken>())
            .Returns(new TtsResult([1], 500, "en-US-Guy", "azure"));
        store
            .PutAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                "audio/mpeg",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("clips/tts-abc.mp3"));
        store
            .GetPlaybackUrlAsync("clips/tts-abc.mp3", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>("key not found"));

        ActionResult result = await action.ExecuteAsync(
            Context(),
            Action(("text", "hi there"), ("voice", "en-US-Guy"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("key not found");
    }
}
