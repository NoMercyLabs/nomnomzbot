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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tts.PipelineActions;

/// <summary>
/// Pipeline action <c>tts_synthesize</c>: synthesizes an utterance server-side and hands the RESULT to the
/// rest of the pipeline instead of playing it — the general-purpose sibling of <c>play_tts</c> (which
/// speaks immediately on the standard TTS overlay bus). Any step after this one can read
/// <c>{{tts.audioUrl}}</c> (a playable URL) and <c>{{tts.durationMs}}</c> (the REAL measured audio
/// length, not a guess) — e.g. to hand an already-synthesized clip + its exact duration to a
/// <c>widget_event</c> payload, or to size a <c>wait</c> step precisely around it. Text that can get
/// the channel banned makes no audio, like every other spoken line. The rest of the TTS gate (role, bits,
/// censor, ledger, mod approval) is <c>play_tts</c>'s job; this step is for a streamer-authored line.
/// </summary>
public sealed class TtsSynthesizeAction : ICommandAction
{
    private readonly ITemplateResolver _resolver;
    private readonly ITtsService _tts;
    private readonly ITtsConfigService _ttsConfig;
    private readonly ISoundClipStore _audioStore;
    private readonly ITtsLexiconService _lexicon;
    private readonly ISpokenNameFormatter _spokenNames;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly ISoundClipOverlayNotifier _audioBus;
    private readonly IChannelAudioMixService _mix;
    private readonly IChannelRegistry _channels;
    private readonly TimeProvider _time;

    /// <summary>How long a line for the TTS page is held while no TTS page is open.</summary>
    private static readonly TimeSpan SourceWait = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan SourcePollInterval = TimeSpan.FromSeconds(1);

    public string ActionType => "tts_synthesize";

    public IReadOnlyList<string> OutputVariables =>
        ["tts.audioUrl", "tts.durationMs", "tts.voiceId"];

    public LocalizedText Category => new("pipeline.category.tts");

    public LocalizedText Description => new("pipeline.tts_synthesize.description");

    public bool ResolvesOwnTemplates => true;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "text",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.tts_synthesize.text.help")
            ),
            new(
                "voice",
                PipelineActionFieldKind.Voice,
                Templated: true,
                Description: new("pipeline.tts_synthesize.voice.help")
            ),
            new(
                "rate",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.tts_synthesize.rate.help")
            ),
            new(
                "pitch",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.tts_synthesize.pitch.help")
            ),
            new(
                "play_on_audio",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.tts_synthesize.play_on_audio.help")
            ),
        ];

    public TtsSynthesizeAction(
        ITemplateResolver resolver,
        ITtsService tts,
        ITtsConfigService ttsConfig,
        ISoundClipStore audioStore,
        ITtsLexiconService lexicon,
        ISpokenNameFormatter spokenNames,
        IOverlayPresenceRegistry presence,
        ISoundClipOverlayNotifier audioBus,
        IChannelAudioMixService mix,
        IChannelRegistry channels,
        TimeProvider time
    )
    {
        _channels = channels;
        _time = time;
        _presence = presence;
        _audioBus = audioBus;
        _mix = mix;
        _resolver = resolver;
        _tts = tts;
        _ttsConfig = ttsConfig;
        _audioStore = audioStore;
        _lexicon = lexicon;
        _spokenNames = spokenNames;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        bool playOnAudio = string.Equals(
            action.GetString("play_on_audio"),
            "true",
            StringComparison.OrdinalIgnoreCase
        );

        // Held before any synthesis: a TTS page that opens within the wait gets the line. If none does, the
        // failure sends the redemption to the refund and the chat answer of the reward handler, once.
        Guid speechChannel = PipelineConfigChannel.Of(_channels, ctx);
        if (playOnAudio && !await WaitForTtsSourceAsync(speechChannel, ctx.CancellationToken))
            return ActionResult.Failure(
                "tts_synthesize: no TTS Caption overlay is connected, so the speech cannot be heard on stream."
            );

        string template = action.GetString("text") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(template))
            return ActionResult.Failure("tts_synthesize requires a 'text' parameter.");

        string text = await _resolver.ResolveAsync(
            template,
            ctx.Variables,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (string.IsNullOrWhiteSpace(text))
            return ActionResult.Failure("tts_synthesize resolved to empty text.");

        if (
            ctx.Variables.TryGetValue("input.held", out string? held)
            && held.Equals("true", StringComparison.OrdinalIgnoreCase)
            && ctx.Variables.TryGetValue("input", out string? input)
            && !string.IsNullOrWhiteSpace(input)
            && (
                ViewerWordsTemplate.IsIn(template) || text.Contains(input, StringComparison.Ordinal)
            )
        )
            return ActionResult.Failure("Redemption text is held by AutoMod.");
        if (TtsSpeechSafety.Holds(text))
            return ActionResult.Failure($"tts_synthesize: {TtsSpeechSafety.RefusalMessage}");

        string voiceTemplate = action.GetString("voice") ?? string.Empty;
        string? voiceId = null;
        if (!string.IsNullOrWhiteSpace(voiceTemplate))
        {
            string resolvedVoice = await _resolver.ResolveAsync(
                voiceTemplate,
                ctx.Variables,
                ctx.BroadcasterId,
                ctx.CancellationToken
            );
            voiceId = string.IsNullOrWhiteSpace(resolvedVoice) ? null : resolvedVoice;
        }
        if (string.IsNullOrWhiteSpace(voiceId))
        {
            Result<TtsConfigDto> config = await _ttsConfig.GetConfigAsync(
                speechChannel,
                ctx.CancellationToken
            );
            voiceId = config.IsSuccess ? config.Value.DefaultVoiceId : null;
        }
        if (string.IsNullOrWhiteSpace(voiceId))
            return ActionResult.Failure(
                "tts_synthesize: no TTS voice configured for this channel."
            );

        // A templated `voice` field can resolve to anything at runtime — validate it against the catalogue
        // (case-insensitively, tts.md §6.2) before synthesizing, so an unknown voice fails honestly instead of
        // the provider silently substituting a different one and this step reporting the requested id as spoken.
        if (!string.IsNullOrWhiteSpace(voiceTemplate))
        {
            Result<PagedList<TtsVoiceDto>> voiceSearch = await _ttsConfig.SearchVoicesAsync(
                new TtsVoiceQuery(Q: voiceId, PageSize: 200),
                ctx.CancellationToken
            );
            bool voiceKnown =
                voiceSearch.IsSuccess
                && voiceSearch.Value.Items.Any(v =>
                    string.Equals(v.Id, voiceId, StringComparison.OrdinalIgnoreCase)
                );
            if (!voiceKnown)
                return ActionResult.Failure(
                    $"tts_synthesize: TTS voice '{voiceId}' does not exist."
                );
        }

        TtsPronouncedText pronounced = await _lexicon.PronounceAsync(
            speechChannel,
            text,
            ctx.CancellationToken
        );
        // Checked again: a pronunciation rule changes what is really said.
        if (TtsSpeechSafety.Holds(pronounced.Text))
            return ActionResult.Failure($"tts_synthesize: {TtsSpeechSafety.RefusalMessage}");
        string spokenText = _spokenNames.ApplyToText(
            pronounced.Text,
            SpokenNameVariables.From(ctx.Variables, ctx.TriggeredByDisplayName)
        );
        double? rate = action.GetDouble("rate");
        double? pitch = action.GetDouble("pitch");
        // A text with exact sounds travels as one block; a text without them keeps the plain path.
        TtsResult synth = (pronounced.Phonemes.Count == 0) switch
        {
            true => await _tts.SynthesizeAsync(
                spokenText,
                voiceId,
                rate,
                pitch,
                ctx.CancellationToken
            ),
            false => await _tts.SynthesizeSegmentsAsync(
                [new(spokenText, voiceId, rate, pitch, Phonemes: pronounced.Phonemes)],
                ctx.CancellationToken
            ),
        };
        if (synth.AudioData.Length == 0)
            return ActionResult.Failure("tts_synthesize: the TTS provider returned no audio.");

        string fileName = $"tts-{Guid.CreateVersion7():n}.mp3";
        using MemoryStream audio = new(synth.AudioData);
        Result<string> stored = await _audioStore.PutAsync(
            speechChannel,
            fileName,
            audio,
            "audio/mpeg",
            ctx.CancellationToken
        );
        if (stored.IsFailure)
            return ActionResult.Failure(
                $"tts_synthesize: could not store the synthesized audio ({stored.ErrorMessage})."
            );

        Result<string> url = await _audioStore.GetPlaybackUrlAsync(
            stored.Value,
            ctx.CancellationToken
        );
        if (url.IsFailure)
            return ActionResult.Failure(
                $"tts_synthesize: could not resolve a playback URL ({url.ErrorMessage})."
            );

        ctx.Variables["tts.audioUrl"] = url.Value;
        ctx.Variables["tts.durationMs"] = synth.DurationMs.ToString();
        ctx.Variables["tts.voiceId"] = synth.VoiceId;

        if (playOnAudio)
            await PlayOnTtsPageAsync(ctx, url.Value, synth.DurationMs);

        return ActionResult.Success(
            $"tts_synthesize:{synth.VoiceId} durationMs={synth.DurationMs}"
        );
    }

    private async Task<bool> WaitForTtsSourceAsync(Guid broadcasterId, CancellationToken ct)
    {
        long started = _time.GetTimestamp();
        while (!_presence.IsTtsSourceConnected(broadcasterId))
        {
            if (_time.GetElapsedTime(started) >= SourceWait)
                return false;
            await Task.Delay(SourcePollInterval, _time, ct);
        }
        return true;
    }

    /// <summary>Sends the clip to the channel's TTS Caption page at the channel's TTS volume (tts x master).</summary>
    private async Task PlayOnTtsPageAsync(PipelineExecutionContext ctx, string url, int durationMs)
    {
        Result<ChannelAudioMixDto> mix = await _mix.GetAsync(
            PipelineConfigChannel.Of(_channels, ctx),
            ctx.CancellationToken
        );
        int volume = mix.IsSuccess ? (int)Math.Round(mix.Value.TtsPlaybackVolume * 100) : 100;

        // The chat's own channel: the notifier asks its lockdown too, then plays on the main channel's page.
        await _audioBus.PlayTtsAsync(
            ctx.BroadcasterId,
            new(Guid.Empty, url, volume, durationMs),
            ctx.CancellationToken
        );
    }
}
