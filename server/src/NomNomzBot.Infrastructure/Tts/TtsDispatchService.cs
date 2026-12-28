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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// The TTS utterance orchestrator (tts.md §3.4). Gates a request on the channel's enabled flag + character cap,
/// applies the opt-out light profanity censor (§3.5), resolves the voice (per-viewer → channel default → first
/// available), then synthesizes the audio server-side on every plane (<c>self_host</c>/<c>byok</c>; a stored
/// retired <c>client_edge</c> mode is treated as <c>self_host</c>), stores it through the shared sound-clip store, and
/// push it to the overlay's audio bus. Every plane appends a truthful usage-ledger row — unless the channel requires
/// moderator approval, in which case the utterance is held in the approval queue (P.1a) for a mod to approve or
/// reject. A rejected request synthesizes nothing and charges nothing.
/// </summary>
public sealed class TtsDispatchService : ITtsDispatchService
{
    private const int QueueTtlMinutes = 10;

    /// <summary>The most parts one segmented request may carry — a guard against a runaway script or flow.</summary>
    private const int MaxSegments = 20;

    private readonly ITtsService _tts;
    private readonly IByokTtsProviderFactory _byokProviders;
    private readonly ITtsConfigService _config;
    private readonly ITtsLexiconService _lexicon;
    private readonly ISpokenNameFormatter _spokenNames;
    private readonly ITtsProfanityCensor _censor;
    private readonly ISoundClipStore _audioStore;
    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly IBillingTierService _tiers;
    private readonly IUsageMeteringService _usage;
    private readonly ITtsChannelSerializer _serializer;
    private readonly ITtsSceneReservation _sceneReservation;
    private readonly TimeProvider _clock;
    private readonly Random _random;
    private readonly IRewardService? _rewards;
    private readonly TtsPaidLineLedger? _paidLines;
    private readonly ILogger<TtsDispatchService> _logger;
    private readonly SemaphoreSlim _preparationGate = new(1, 1);

    public TtsDispatchService(
        ITtsService tts,
        IByokTtsProviderFactory byokProviders,
        ITtsConfigService config,
        ITtsLexiconService lexicon,
        ISpokenNameFormatter spokenNames,
        ITtsProfanityCensor censor,
        ISoundClipStore audioStore,
        IApplicationDbContext db,
        IEventBus eventBus,
        IBillingTierService tiers,
        IUsageMeteringService usage,
        ITtsChannelSerializer serializer,
        ITtsSceneReservation sceneReservation,
        TimeProvider clock,
        ILogger<TtsDispatchService> logger,
        Random? random = null,
        IRewardService? rewards = null,
        TtsPaidLineLedger? paidLines = null
    )
    {
        _rewards = rewards;
        _paidLines = paidLines;
        _tts = tts;
        _byokProviders = byokProviders;
        _config = config;
        _lexicon = lexicon;
        _spokenNames = spokenNames;
        _censor = censor;
        _audioStore = audioStore;
        _db = db;
        _eventBus = eventBus;
        _tiers = tiers;
        _usage = usage;
        _serializer = serializer;
        _sceneReservation = sceneReservation;
        _clock = clock;
        _logger = logger;
        _random = random ?? Random.Shared;
    }

    public Task<Result<TtsDispatchOutcome>> RequestSpeakAsync(
        TtsSpeakRequest request,
        CancellationToken ct = default
    ) => RequestSpeakCoreAsync(request, null, ct);

    public async Task<Result<TtsDispatchOutcome>> RequestPreparedSpeakAsync(
        TtsSpeakRequest request,
        TtsPreparedClip? prepared,
        CancellationToken ct = default
    )
    {
        await _preparationGate.WaitAsync(ct);
        try
        {
            return await RequestSpeakCoreAsync(request, prepared, ct);
        }
        finally
        {
            _preparationGate.Release();
        }
    }

    public async Task<TtsPreparation> PrepareSpeakAsync(
        TtsSpeakRequest request,
        CancellationToken ct = default
    )
    {
        request = WithEmotesSpoken(request);
        if (TtsSpeechSafety.Holds(request))
            return TtsPreparation.Skipped;
        string text;
        string voiceId;
        IReadOnlyList<TtsSegment>? segments;
        TtsConfigDto config;
        ITtsProvider? byokProvider = null;

        // Planning touches scoped configuration, voice and lexicon stores. Finish that work before
        // another preparation uses the same DbContext; provider synthesis runs outside this gate.
        await _preparationGate.WaitAsync(ct);
        try
        {
            Result<TtsConfigDto> configResult = await _config.GetConfigAsync(
                request.BroadcasterId,
                ct
            );
            if (configResult.IsFailure)
                return TtsPreparation.Skipped;
            config = configResult.Value;
            if (
                config.ProviderBudgets is { Count: > 0 }
                || !string.IsNullOrWhiteSpace(request.ProviderOverride)
            )
                return TtsPreparation.Skipped;
            if (config.Mode == "byok")
            {
                Result<ITtsProvider> provider = await _byokProviders.CreateForChannelAsync(
                    request.BroadcasterId,
                    config.DefaultProvider,
                    ct
                );
                if (provider.IsFailure)
                    return TtsPreparation.Skipped;
                byokProvider = provider.Value;
            }
            int cap = await ResolveCapAsync(request.BroadcasterId, config, ct);
            IReadOnlyList<string>? names = KnownNames(request);
            if (request.Segments is { Count: > 0 } parts)
            {
                if (parts.Count > MaxSegments)
                    return TtsPreparation.Skipped;
                List<TtsSegment> preparedSegments = [];
                foreach (TtsSpeakSegment part in parts)
                {
                    string partText = part.Text.Trim();
                    if (partText.Length == 0)
                        continue;
                    if (request.Speaker == TtsSpeaker.Bot || part.Speaker is not null)
                        partText = CutToCap(partText, cap);
                    if (partText.Length > cap)
                        return TtsPreparation.Skipped;
                    if (config.ProfanityCensorEnabled)
                        partText = _censor.Censor(partText).Text;
                    if (string.IsNullOrWhiteSpace(partText))
                        continue;
                    string? named = string.IsNullOrWhiteSpace(part.VoiceId) switch
                    {
                        true => request.VoiceIdOverride,
                        false => part.VoiceId,
                    };
                    string? partVoice = string.IsNullOrWhiteSpace(named) switch
                    {
                        true => await ResolveVoiceAsync(
                            request.BroadcasterId,
                            new(
                                part.SpeakerTwitchUserId ?? request.RequestedByTwitchUserId,
                                request.RequesterPlatform
                            ),
                            null,
                            config,
                            false,
                            part.Speaker ?? request.Speaker,
                            ct
                        ),
                        false => named,
                    };
                    if (string.IsNullOrWhiteSpace(partVoice))
                        return TtsPreparation.Skipped;
                    TtsPronouncedText partSpoken = await _lexicon.PronounceAsync(
                        request.BroadcasterId,
                        partText,
                        ct
                    );
                    partText = _spokenNames.ApplyToText(partSpoken.Text, names);
                    preparedSegments.Add(
                        new(
                            partText,
                            partVoice,
                            part.RatePercent,
                            part.PitchPercent,
                            Math.Max(0, part.BreakAfterMs),
                            part.VolumePercent,
                            part.Stressed,
                            SoundsOf(partSpoken)
                        )
                    );
                }
                if (preparedSegments.Count == 0)
                    return TtsPreparation.Skipped;
                segments = preparedSegments;
                text = string.Join(' ', preparedSegments.Select(s => s.Text));
                voiceId = preparedSegments[0].VoiceId;
            }
            else
            {
                text = request.Text.Trim();
                if (request.Speaker == TtsSpeaker.Bot)
                    text = CutToCap(text, cap);
                if (text.Length == 0 || text.Length > cap)
                    return TtsPreparation.Skipped;
                if (config.ProfanityCensorEnabled)
                    text = _censor.Censor(text).Text;
                if (string.IsNullOrWhiteSpace(text))
                    return TtsPreparation.Skipped;
                string? resolvedVoice = await ResolveVoiceAsync(
                    request.BroadcasterId,
                    RequesterOf(request),
                    request.VoiceIdOverride,
                    config,
                    false,
                    request.Speaker,
                    ct
                );
                if (string.IsNullOrWhiteSpace(resolvedVoice))
                    return TtsPreparation.Skipped;
                voiceId = resolvedVoice;
                TtsPronouncedText spoken = await _lexicon.PronounceAsync(
                    request.BroadcasterId,
                    text,
                    ct
                );
                text = _spokenNames.ApplyToText(spoken.Text, names);
                segments = OneBlockWithSounds(
                    text,
                    voiceId,
                    request.RatePercent,
                    request.PitchPercent,
                    spoken
                );
            }
        }
        finally
        {
            _preparationGate.Release();
        }

        return new(
            SynthesizePreparedAsync(request, config, text, voiceId, segments, byokProvider, ct)
        );
    }

    private static IReadOnlyList<TtsPhoneme>? SoundsOf(TtsPronouncedText spoken) =>
        spoken.Phonemes.Count == 0 ? null : spoken.Phonemes;

    // A plain text has no place for exact sounds, so a text with sounds travels as one block. A text
    // without them keeps the plain path.
    private static IReadOnlyList<TtsSegment>? OneBlockWithSounds(
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent,
        TtsPronouncedText spoken
    ) =>
        (spoken.Phonemes.Count == 0) switch
        {
            true => null,
            false => [new(text, voiceId, ratePercent, pitchPercent, Phonemes: spoken.Phonemes)],
        };

    private async Task<Result<TtsPreparedClip?>> SynthesizePreparedAsync(
        TtsSpeakRequest request,
        TtsConfigDto config,
        string text,
        string voiceId,
        IReadOnlyList<TtsSegment>? segments,
        ITtsProvider? byokProvider,
        CancellationToken ct
    )
    {
        long started = _clock.GetTimestamp();
        Result<TtsResult> audio = await SynthesizeAudioAsync(
            request.BroadcasterId,
            config,
            text,
            voiceId,
            request.RatePercent,
            request.PitchPercent,
            segments,
            ct,
            byokProvider
        );
        return audio.IsFailure switch
        {
            true => Result.Failure<TtsPreparedClip?>(audio.ErrorMessage!, audio.ErrorCode!),
            false => Result.Success<TtsPreparedClip?>(
                new(
                    request.BroadcasterId,
                    text,
                    voiceId,
                    config.Mode,
                    config.DefaultProvider,
                    request.RatePercent,
                    request.PitchPercent,
                    segments,
                    audio.Value,
                    ElapsedMs(started)
                )
            ),
        };
    }

    private async Task<Result<TtsDispatchOutcome>> RequestSpeakCoreAsync(
        TtsSpeakRequest request,
        TtsPreparedClip? prepared,
        CancellationToken ct
    )
    {
        Result<TtsDispatchOutcome> outcome = await DispatchAsync(request, prepared, ct);
        if (outcome.IsFailure && request.Source is { RefundsOnRefusal: true } source)
            await TtsRedemptionRefund.RefundAsync(
                _rewards,
                _logger,
                request.BroadcasterId,
                source,
                outcome.ErrorMessage,
                ct
            );
        return outcome;
    }

    /// <summary>
    /// Sends the line to the overlay. A paid line stands in the ledger before the page can report it, so a cleared
    /// queue refunds it when nobody heard it.
    /// </summary>
    private async Task PublishLineAsync(
        TtsUtteranceDispatchedEvent line,
        int lineId,
        TtsRequestSource? source,
        CancellationToken ct
    )
    {
        if (source is not null)
            _paidLines?.Record(line.BroadcasterId, lineId, source, _clock.GetUtcNow());
        try
        {
            await _eventBus.PublishAsync(line, ct);
        }
        finally
        {
            _paidLines?.MarkSent(line.BroadcasterId, lineId);
        }
    }

    private async Task<Result<TtsDispatchOutcome>> DispatchAsync(
        TtsSpeakRequest request,
        TtsPreparedClip? prepared,
        CancellationToken ct
    )
    {
        request = WithEmotesSpoken(request);
        Result<TtsConfigDto> configResult = await _config.GetConfigAsync(request.BroadcasterId, ct);
        if (configResult.IsFailure)
            return Result.Failure<TtsDispatchOutcome>(
                configResult.ErrorMessage!,
                configResult.ErrorCode!
            );
        TtsConfigDto config = configResult.Value;

        Result providerSelection = await ValidateProviderSelectionAsync(request, config, ct);
        if (providerSelection.IsFailure)
            return Result.Failure<TtsDispatchOutcome>(
                providerSelection.ErrorMessage!,
                providerSelection.ErrorCode!
            );

        if (!config.IsEnabled)
            return await RejectRequestAsync(
                request,
                "disabled",
                "TTS is disabled for this channel.",
                "FEATURE_DISABLED",
                ct
            );

        if (TtsSpeechSafety.Holds(request))
            return await RejectRequestAsync(
                request,
                "bannable_speech",
                TtsSpeechSafety.RefusalMessage,
                "VALIDATION_FAILED",
                ct
            );

        // Bits gate (P.1 MinBitsToTts): when set, only messages carrying at least that many bits are read.
        // A request paid elsewhere (a channel point redemption) skips this and the role floor below.
        // A Super Chat or a Kick gift carries money, not bits, so only the bits gate is skipped.
        if (
            request is { AlreadyPaid: false, PaidInMoney: false }
            && config.MinBitsToTts is { } minBits
            && request.BitsAmount < minBits
        )
            return await RejectRequestAsync(
                request,
                "bits_gate",
                $"TTS on this channel needs at least {minBits} bits.",
                "VALIDATION_FAILED",
                ct
            );

        // Community-standing floor (MinPermission). It was stored, editable in the dashboard and read by
        // NOTHING — a channel set to "moderators only" was read out for every viewer, which is the opposite
        // of what the setting says. An unknown standing is treated as the lowest, never waved through.
        if (
            !request.AlreadyPaid
            && !MeetsStandingFloor(request.CommunityStanding, config.MinPermission)
        )
            return await RejectRequestAsync(
                request,
                "standing_gate",
                "TTS on this channel is limited to a higher role.",
                "FORBIDDEN",
                ct
            );

        if (await IsOnCooldownAsync(request, config.CooldownSeconds, ct))
            return await RejectRequestAsync(
                request,
                "cooldown",
                $"Wait {config.CooldownSeconds} seconds between TTS messages.",
                "RATE_LIMITED",
                ct
            );

        if (request.Segments is { Count: > 0 })
            return await RequestSegmentsAsync(request, config, ct, prepared);

        string text = request.Text.Trim();
        if (text.Length == 0)
            return await RejectRequestAsync(
                request,
                "empty",
                "Nothing to say.",
                "VALIDATION_FAILED",
                ct
            );

        int cap = await ResolveCapAsync(request.BroadcasterId, config, ct);
        if (request.Speaker == TtsSpeaker.Bot)
            text = CutToCap(text, cap);
        if (text.Length > cap)
            return await RejectRequestAsync(
                request,
                "too_long",
                $"That message is too long to read out ({text.Length}/{cap} characters).",
                "VALIDATION_FAILED",
                ct
            );

        // Opt-out light swear filter (§3.5): mask mild profanity before it is ever synthesized. If nothing survives
        // (e.g. the whole message was filtered away), reject rather than speak silence.
        string spokenText = text;
        bool wasCensored = false;
        if (config.ProfanityCensorEnabled)
        {
            TtsCensorResult censored = _censor.Censor(text);
            spokenText = censored.Text;
            wasCensored = censored.WasCensored;
            if (string.IsNullOrWhiteSpace(spokenText))
                return await RejectRequestAsync(
                    request,
                    "empty_after_censor",
                    "Nothing left to say after filtering.",
                    "VALIDATION_FAILED",
                    ct
                );
        }

        string? voiceId = await ResolveVoiceAsync(
            request.BroadcasterId,
            RequesterOf(request),
            request.VoiceIdOverride,
            config,
            request.AssignVoiceIfMissing,
            request.Speaker,
            ct
        );
        if (string.IsNullOrWhiteSpace(voiceId))
            return await RejectRequestAsync(
                request,
                "no_voice",
                "No TTS voice is available.",
                "VALIDATION_FAILED",
                ct
            );

        // A caller-supplied override (e.g. a pipeline step's templated `voice` field) is honored ONLY when it
        // names a real catalogue voice — matched case-insensitively, same as VoiceExistsAsync/SearchVoicesAsync
        // (tts.md §6.2). An unknown id fails honestly instead of silently falling back to a different voice and
        // reporting it as if the requested one spoke.
        if (
            !string.IsNullOrWhiteSpace(request.VoiceIdOverride)
            && !await VoiceExistsAsync(voiceId, ct)
        )
            return await RejectRequestAsync(
                request,
                "unknown_voice",
                $"TTS voice '{voiceId}' does not exist.",
                "VALIDATION_FAILED",
                ct
            );

        // Cautious-streamer gate (P.1a): hold the utterance for a moderator instead of speaking it now.
        if (config.ModApprovalRequired)
            return await EnqueueForApprovalAsync(
                request,
                text,
                spokenText,
                wasCensored,
                voiceId,
                ct
            );

        // A scripted sequence holding the channel's scene reservation (see ITtsSceneReservation) gets its
        // remaining lines played back to back; anything else waits for it to clear before even entering the
        // ordering gate below, so it can never insert its clip ahead of or between that sequence's own lines.
        await _sceneReservation.WaitForClearAsync(request.BroadcasterId, request.SceneToken, ct);

        // Serialized per channel so this utterance synthesizes/pushes to the overlay strictly in the
        // order it was requested — never in whatever order concurrent providers' network calls happen
        // to resolve (see ITtsChannelSerializer).
        await using IAsyncDisposable gate = await _serializer.AcquireAsync(
            request.BroadcasterId,
            ct
        );
        return await DispatchAsync(
            request.BroadcasterId,
            config,
            spokenText,
            voiceId,
            RequesterOf(request),
            wasCensored,
            wasModApproved: null,
            request.StreamId,
            request.ChannelEventId,
            request.RatePercent,
            request.PitchPercent,
            segments: null,
            KnownNames(request),
            ct,
            prepared,
            request.ProviderOverride,
            request.BudgetShare,
            request.SourceMessageId,
            request.Source
        );
    }

    /// <summary>
    /// The effective character cap: the STRICTER of the streamer's own setting and the plan's
    /// tts_max_characters tier limit (monetization-billing §3.3; -1 / self-host = no tier clamp).
    /// </summary>
    private Task<int> ResolveCapAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        CancellationToken ct
    ) => TtsCharacterCap.ResolveAsync(broadcasterId, config, _tiers, ct);

    /// <summary>
    /// Cuts a bot-written line to the cap at the last word break, so a command reply that repeats a viewer's short
    /// argument is read out shortened instead of refused. A viewer's own words still get refused when too long.
    /// </summary>
    private static string CutToCap(string text, int cap)
    {
        if (text.Length <= cap)
            return text;

        string cut = text[..cap];
        int lastSpace = cut.LastIndexOf(' ');
        return (lastSpace > 0 ? cut[..lastSpace] : cut).TrimEnd();
    }

    /// <summary>
    /// The segmented path of <see cref="RequestSpeakAsync"/>: every part passes the same cap, censor and voice
    /// checks as a single text, and one failing part rejects the whole request (never a half-spoken line). A part
    /// that is empty (before or after the censor) is dropped; if none is left the request is rejected. The
    /// approval queue and the client-edge widget hold ONE text and ONE voice, so on those two paths the parts
    /// play as their joined text in the first part's voice.
    /// </summary>
    private async Task<Result<TtsDispatchOutcome>> RequestSegmentsAsync(
        TtsSpeakRequest request,
        TtsConfigDto config,
        CancellationToken ct,
        TtsPreparedClip? prepared
    )
    {
        IReadOnlyList<TtsSpeakSegment> parts = request.Segments!;
        if (parts.Count > MaxSegments)
            return await RejectRequestAsync(
                request,
                "too_many_segments",
                $"A TTS request can carry at most {MaxSegments} segments.",
                "VALIDATION_FAILED",
                ct
            );

        int cap = await ResolveCapAsync(request.BroadcasterId, config, ct);
        List<TtsSegment> segments = [];
        List<string> originals = [];
        bool wasCensored = false;
        // The voice of a part that names none, kept per speaker so a line of bot and viewer parts resolves each once.
        Dictionary<(TtsSpeaker, string), string?> resolvedVoices = [];
        foreach (TtsSpeakSegment part in parts)
        {
            string text = part.Text.Trim();
            if (text.Length == 0)
                continue;
            if (request.Speaker == TtsSpeaker.Bot || part.Speaker is not null)
                text = CutToCap(text, cap);
            if (text.Length > cap)
                return await RejectRequestAsync(
                    request,
                    "too_long",
                    $"That message is too long to read out ({text.Length}/{cap} characters).",
                    "VALIDATION_FAILED",
                    ct
                );

            string spoken = text;
            if (config.ProfanityCensorEnabled)
            {
                TtsCensorResult censored = _censor.Censor(text);
                spoken = censored.Text;
                wasCensored |= censored.WasCensored;
                if (string.IsNullOrWhiteSpace(spoken))
                    continue;
            }

            string? named = string.IsNullOrWhiteSpace(part.VoiceId) switch
            {
                true => request.VoiceIdOverride,
                false => part.VoiceId,
            };
            string? voiceId = string.IsNullOrWhiteSpace(named) ? null : named;
            if (voiceId is null)
            {
                TtsSpeaker speaker = part.Speaker ?? request.Speaker;
                string owner = string.IsNullOrWhiteSpace(part.SpeakerTwitchUserId) switch
                {
                    true => request.RequestedByTwitchUserId,
                    false => part.SpeakerTwitchUserId,
                };
                if (!resolvedVoices.TryGetValue((speaker, owner), out voiceId))
                    resolvedVoices[(speaker, owner)] = voiceId = await ResolveVoiceAsync(
                        request.BroadcasterId,
                        new(owner, request.RequesterPlatform),
                        null,
                        config,
                        request.AssignVoiceIfMissing,
                        speaker,
                        ct
                    );
            }
            if (string.IsNullOrWhiteSpace(voiceId))
                return await RejectRequestAsync(
                    request,
                    "no_voice",
                    "No TTS voice is available.",
                    "VALIDATION_FAILED",
                    ct
                );
            if (!string.IsNullOrWhiteSpace(named) && !await VoiceExistsAsync(voiceId, ct))
                return await RejectRequestAsync(
                    request,
                    "unknown_voice",
                    $"TTS voice '{voiceId}' does not exist.",
                    "VALIDATION_FAILED",
                    ct
                );

            originals.Add(text);
            segments.Add(
                new(
                    spoken,
                    voiceId,
                    part.RatePercent,
                    part.PitchPercent,
                    Math.Max(0, part.BreakAfterMs),
                    part.VolumePercent,
                    part.Stressed,
                    Style: part.Style,
                    SayAs: part.SayAs
                )
            );
        }

        if (segments.Count == 0)
            return await RejectRequestAsync(
                request,
                "empty",
                "Nothing to say.",
                "VALIDATION_FAILED",
                ct
            );

        string spokenText = string.Join(' ', segments.Select(s => s.Text));
        if (config.ModApprovalRequired)
            return await EnqueueForApprovalAsync(
                request,
                string.Join(' ', originals),
                spokenText,
                wasCensored,
                segments[0].VoiceId,
                ct
            );

        await _sceneReservation.WaitForClearAsync(request.BroadcasterId, request.SceneToken, ct);

        await using IAsyncDisposable gate = await _serializer.AcquireAsync(
            request.BroadcasterId,
            ct
        );
        return await DispatchAsync(
            request.BroadcasterId,
            config,
            spokenText,
            segments[0].VoiceId,
            RequesterOf(request),
            wasCensored,
            wasModApproved: null,
            request.StreamId,
            request.ChannelEventId,
            ratePercent: null,
            pitchPercent: null,
            segments,
            KnownNames(request),
            ct,
            prepared,
            request.ProviderOverride,
            request.BudgetShare,
            request.SourceMessageId,
            request.Source
        );
    }

    public async Task<Result> ApproveAsync(
        Guid broadcasterId,
        Guid queueEntryId,
        Guid reviewedByUserId,
        CancellationToken ct = default
    )
    {
        TtsApprovalQueueEntry? entry = await _db.TtsApprovalQueueEntries.FirstOrDefaultAsync(
            e => e.BroadcasterId == broadcasterId && e.Id == queueEntryId && e.Status == "pending",
            ct
        );
        if (entry is null)
            return Result.Failure(
                $"No pending TTS request '{queueEntryId}' was found.",
                "NOT_FOUND"
            );

        // Speak the censored text the moderator reviewed. A synthesis failure leaves the entry pending for retry.
        Result<TtsConfigDto> configResult = await _config.GetConfigAsync(broadcasterId, ct);
        if (configResult.IsFailure)
            return Result.Failure(configResult.ErrorMessage!, configResult.ErrorCode!);

        string spokenText = entry.CensoredText ?? entry.OriginalText;
        await _sceneReservation.WaitForClearAsync(broadcasterId, callerToken: null, ct);
        await using IAsyncDisposable gate = await _serializer.AcquireAsync(broadcasterId, ct);
        // Approval-queue entries have no ChannelEventId of their own — a ModApprovalRequired channel only
        // ever queues chat-triggered utterances (a reward-pipeline play_tts speaks directly), so there is
        // nothing to correlate here. Likewise, the queue entry carries no rate/pitch override — those are a
        // per-call script flourish, never persisted onto the queued entry — so an approved utterance always
        // speaks at the provider's default prosody.
        Result<TtsDispatchOutcome> played = await DispatchAsync(
            broadcasterId,
            configResult.Value,
            spokenText,
            entry.VoiceId,
            new(
                entry.RequestedByTwitchUserId,
                entry.RequesterPlatform,
                await OriginOfAsync(entry, ct)
            ),
            entry.WasCensored,
            wasModApproved: true,
            entry.StreamId,
            channelEventId: null,
            ratePercent: null,
            pitchPercent: null,
            segments: null,
            entry.SpokenNames,
            ct,
            providerOverride: entry.ProviderOverride,
            budgetShare: entry.BudgetShare,
            sourceMessageId: entry.SourceMessageId,
            source: entry switch
            {
                { RewardId: { } rewardId, RedemptionId: { } redemptionId } => new(
                    rewardId,
                    redemptionId
                ),
                _ => null,
            }
        );
        if (played.IsFailure)
            return played;

        entry.Status = "approved";
        entry.ReviewedByUserId = reviewedByUserId;
        entry.ReviewedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        await _eventBus.PublishAsync(
            new TtsUtteranceReviewedEvent
            {
                BroadcasterId = broadcasterId,
                QueueEntryId = entry.Id,
                ReviewedByUserId = reviewedByUserId,
                Decision = "approved",
            },
            ct
        );
        return Result.Success();
    }

    public async Task<Result> RejectAsync(
        Guid broadcasterId,
        Guid queueEntryId,
        Guid reviewedByUserId,
        CancellationToken ct = default
    )
    {
        TtsApprovalQueueEntry? entry = await _db.TtsApprovalQueueEntries.FirstOrDefaultAsync(
            e => e.BroadcasterId == broadcasterId && e.Id == queueEntryId && e.Status == "pending",
            ct
        );
        if (entry is null)
            return Result.Failure(
                $"No pending TTS request '{queueEntryId}' was found.",
                "NOT_FOUND"
            );

        entry.Status = "rejected";
        entry.ReviewedByUserId = reviewedByUserId;
        entry.ReviewedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        await _eventBus.PublishAsync(
            new TtsUtteranceReviewedEvent
            {
                BroadcasterId = broadcasterId,
                QueueEntryId = entry.Id,
                ReviewedByUserId = reviewedByUserId,
                Decision = "rejected",
            },
            ct
        );
        await TtsRedemptionRefund.RefundHeldLineAsync(
            _rewards,
            _logger,
            entry,
            "rejected by a moderator",
            ct
        );
        return Result.Success();
    }

    public async Task<Result<PagedList<TtsQueueEntryDto>>> GetPendingQueueAsync(
        Guid broadcasterId,
        int page,
        int pageSize,
        CancellationToken ct = default
    )
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 100 ? 25 : pageSize;

        IQueryable<TtsApprovalQueueEntry> query = _db
            .TtsApprovalQueueEntries.Where(e =>
                e.BroadcasterId == broadcasterId && e.Status == "pending"
            )
            .OrderByDescending(e => e.CreatedAt);

        int total = await query.CountAsync(ct);
        List<TtsQueueEntryDto> items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new TtsQueueEntryDto(
                e.Id,
                e.RequestedByTwitchUserId,
                e.RequestedByDisplayName,
                e.OriginalText,
                e.CensoredText,
                e.VoiceId,
                e.WasCensored,
                e.Status,
                e.CreatedAt,
                e.ExpiresAt,
                e.SourceMessageId
            ))
            .ToListAsync(ct);

        return Result.Success(new PagedList<TtsQueueEntryDto>(items, page, pageSize, total));
    }

    public async Task<Result<TtsHeldLine>> FindHeldLineAsync(
        Guid broadcasterId,
        TtsHeldLineQuery wanted,
        CancellationToken ct = default
    )
    {
        IQueryable<TtsApprovalQueueEntry> held = _db.TtsApprovalQueueEntries.Where(entry =>
            entry.BroadcasterId == broadcasterId && entry.Status == "pending"
        );
        if (wanted.LineId is { } lineId)
            held = held.Where(entry => entry.Id == lineId);
        if (wanted.RequesterId is { } requesterId)
            held = held.Where(entry =>
                entry.RequestedByTwitchUserId == requesterId
                && entry.RequesterPlatform == wanted.RequesterPlatform
            );

        // Two rows are enough to know whether the choice is clear.
        List<TtsHeldLine> oldest = await held.OrderBy(entry => entry.CreatedAt)
            .Take(2)
            .Select(entry => new TtsHeldLine(
                entry.Id,
                entry.RequestedByDisplayName ?? entry.RequestedByTwitchUserId
            ))
            .ToListAsync(ct);

        bool nothingNamed = wanted is { LineId: null, RequesterId: null };
        return oldest switch
        {
            [] => Result.Failure<TtsHeldLine>("No such speech line waits for review.", "NOT_FOUND"),
            [_, _] when nothingNamed => Result.Failure<TtsHeldLine>(
                "More than one speech line waits for review. Pick the viewer whose line you mean.",
                "CONFLICT"
            ),
            _ => Result.Success(oldest[0]),
        };
    }

    /// <summary>The text (and every segment) with the emotes the caller named said as their names, not their prefixes.</summary>
    private TtsSpeakRequest WithEmotesSpoken(TtsSpeakRequest request)
    {
        if (request.Emotes is not { Codes.Count: > 0 } emotes)
            return request;

        string Spoken(string text) =>
            TtsEmoteSpokenNames.Rewrite(text, emotes.Codes, emotes.OwnerLogin, _spokenNames.Format);

        return request with
        {
            Text = Spoken(request.Text),
            Segments = request
                .Segments?.Select(segment => segment with { Text = Spoken(segment.Text) })
                .ToList(),
        };
    }

    /// <summary>Includes the requester even when a producer supplies no separate name list.</summary>
    private static List<string> KnownNames(TtsSpeakRequest request)
    {
        List<string> names = request.SpokenNames?.ToList() ?? [];
        if (!string.IsNullOrWhiteSpace(request.RequestedByDisplayName))
            names.Add(request.RequestedByDisplayName);
        return names;
    }

    /// <summary>Holds a passing utterance in the approval queue (P.1a) and emits <c>TtsUtteranceQueuedEvent</c>.</summary>
    private async Task<Result<TtsDispatchOutcome>> EnqueueForApprovalAsync(
        TtsSpeakRequest request,
        string originalText,
        string spokenText,
        bool wasCensored,
        string voiceId,
        CancellationToken ct
    )
    {
        string provider = request.ProviderOverride ?? await ResolveProviderAsync(voiceId, ct);
        TtsApprovalQueueEntry entry = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = request.BroadcasterId,
            RequestedByUserId = request.RequestedByUserId,
            RequestedByTwitchUserId = request.RequestedByTwitchUserId,
            RequesterPlatform = request.RequesterPlatform,
            RequestedByDisplayName = request.RequestedByDisplayName,
            OriginalText = originalText,
            CensoredText = wasCensored ? spokenText : null,
            VoiceId = voiceId,
            Provider = provider,
            ProviderOverride = request.ProviderOverride,
            BudgetShare = request.BudgetShare,
            Status = "pending",
            WasCensored = wasCensored,
            SourceMessageId = request.SourceMessageId,
            StreamId = request.StreamId,
            RewardId = request.Source?.RewardId,
            RedemptionId = request.Source?.RedemptionId,
            SpokenNames = KnownNames(request),
            ExpiresAt = _clock.GetUtcNow().UtcDateTime.AddMinutes(QueueTtlMinutes),
        };
        _db.TtsApprovalQueueEntries.Add(entry);
        await _db.SaveChangesAsync(ct);

        await _eventBus.PublishAsync(
            new TtsUtteranceQueuedEvent
            {
                BroadcasterId = request.BroadcasterId,
                QueueEntryId = entry.Id,
                OriginalText = originalText,
                WasCensored = wasCensored,
                RequestedByTwitchUserId = request.RequestedByTwitchUserId,
                RequesterPlatform = request.RequesterPlatform,
            },
            ct
        );

        return Result.Success(
            new TtsDispatchOutcome(
                TtsDispatchDisposition.Queued,
                voiceId,
                provider,
                spokenText.Length,
                0,
                null
            )
        );
    }

    private async Task<Result<TtsResult>> SynthesizeAudioAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent,
        IReadOnlyList<TtsSegment>? segments,
        CancellationToken ct,
        ITtsProvider? preparedProvider = null
    )
    {
        try
        {
            if (config.Mode == "byok")
            {
                ITtsProvider provider;
                if (preparedProvider is not null)
                    provider = preparedProvider;
                else
                {
                    Result<ITtsProvider> created = await _byokProviders.CreateForChannelAsync(
                        broadcasterId,
                        config.DefaultProvider,
                        ct
                    );
                    if (created.IsFailure)
                        return Result.Failure<TtsResult>(
                            $"The channel's {config.DefaultProvider} key is not usable: {created.ErrorMessage}",
                            "BYOK_UNAVAILABLE"
                        );
                    provider = created.Value;
                }
                TtsSynthesisResult result = (segments is null) switch
                {
                    true => await provider.SynthesizeAsync(
                        text,
                        voiceId,
                        ratePercent,
                        pitchPercent,
                        ct
                    ),
                    false => await provider.SynthesizeSegmentsAsync(segments, ct),
                };
                return Result.Success(
                    new TtsResult(
                        result.AudioData,
                        result.DurationMs,
                        result.VoiceId,
                        result.Provider
                    )
                );
            }

            TtsResult audio = (segments is null) switch
            {
                true => await _tts.SynthesizeAsync(text, voiceId, ratePercent, pitchPercent, ct),
                false => await _tts.SynthesizeSegmentsAsync(segments, ct),
            };
            return Result.Success(audio);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "TTS synthesis failed for channel {Channel}.", broadcasterId);
            return Result.Failure<TtsResult>(
                "The TTS provider could not synthesize this utterance.",
                "SERVICE_UNAVAILABLE"
            );
        }
    }

    private sealed record TtsBudgetedAudio(TtsResult Audio, string Share, string? FallbackReason);

    private async Task<string?> VoiceForProviderAsync(
        string provider,
        string voiceId,
        ITtsProvider adapter,
        CancellationToken ct
    )
    {
        TtsVoice? requested = await _db
            .TtsVoices.AsNoTracking()
            .FirstOrDefaultAsync(voice => voice.Id == voiceId, ct);
        if (provider is "edge" or "azure")
            return requested?.Provider == "elevenlabs" ? TtsVoice.FallbackDefaultVoiceId : voiceId;
        if (requested?.Provider == provider)
            return voiceId;

        string? catalogueVoice = await _db
            .TtsVoices.AsNoTracking()
            .Where(voice => voice.Provider == provider)
            .OrderByDescending(voice => voice.IsDefault)
            .ThenBy(voice => voice.Id)
            .Select(voice => voice.Id)
            .FirstOrDefaultAsync(ct);
        if (catalogueVoice is not null)
            return catalogueVoice;

        try
        {
            IReadOnlyList<TtsVoiceInfo> voices = await adapter.GetVoicesAsync(ct);
            return voices.FirstOrDefault()?.Id;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "TTS voice lookup failed for provider {Provider}.", provider);
            return null;
        }
    }

    private async Task<Result> ValidateProviderSelectionAsync(
        TtsSpeakRequest request,
        TtsConfigDto config,
        CancellationToken ct
    )
    {
        string provider = string.IsNullOrWhiteSpace(request.ProviderOverride) switch
        {
            true => config.DefaultProvider,
            false => request.ProviderOverride.Trim().ToLowerInvariant(),
        };
        if (!TtsConfigOptions.Providers.Contains(provider))
            return Errors.ValidationFailed($"Unknown TTS provider '{provider}'.");
        if (!string.IsNullOrWhiteSpace(request.ProviderOverride))
        {
            Result<ITtsProvider> configured = await _byokProviders.CreateForChannelAsync(
                request.BroadcasterId,
                provider,
                ct
            );
            if (configured.IsFailure)
                return Errors.ValidationFailed($"TTS provider '{provider}' is not configured.");
        }
        if (!string.IsNullOrWhiteSpace(request.BudgetShare))
        {
            TtsProviderBudgetStatusDto? budget = config.ProviderBudgets?.FirstOrDefault(item =>
                item.Provider == provider
            );
            if (budget is null || !budget.Shares.Any(item => item.Name == request.BudgetShare))
                return Errors.ValidationFailed(
                    $"TTS share '{request.BudgetShare}' is not configured for '{provider}'."
                );
        }
        return Result.Success();
    }

    private async Task<Result<TtsBudgetedAudio>> SynthesizeBudgetedAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent,
        IReadOnlyList<TtsSegment>? segments,
        TtsRequester requester,
        bool wasCensored,
        bool? wasModApproved,
        Guid? streamId,
        string? providerOverride,
        string? requestedShare,
        CancellationToken ct,
        string? failedProvider = null
    )
    {
        string first = string.IsNullOrWhiteSpace(providerOverride) switch
        {
            true => config.DefaultProvider,
            false => providerOverride.Trim().ToLowerInvariant(),
        };
        if (!TtsConfigOptions.Providers.Contains(first))
            return Errors
                .ValidationFailed($"Unknown TTS provider '{first}'.")
                .ToTyped<TtsBudgetedAudio>();

        List<string> candidates = [first];
        foreach (string provider in config.FallbackProviders ?? [])
            if (!candidates.Contains(provider))
                candidates.Add(provider);
        if (failedProvider is not null)
            candidates.Remove(failedProvider);

        string? reason = failedProvider is null ? null : "provider_failure";
        foreach (string provider in candidates)
        {
            TtsProviderBudgetStatusDto? budget = config.ProviderBudgets?.FirstOrDefault(item =>
                item.Provider == provider
            );
            string share = string.IsNullOrWhiteSpace(requestedShare) switch
            {
                true => "default",
                false => requestedShare.Trim(),
            };
            if (budget is null && provider != first)
                share = "default";
            TtsBudgetShareStatusDto? shareBudget = budget?.Shares.FirstOrDefault(item =>
                item.Name == share
            );
            if (budget is not null && shareBudget is null && share != "default")
            {
                if (provider == first)
                    return Errors
                        .ValidationFailed(
                            $"TTS share '{share}' is not configured for '{provider}'."
                        )
                        .ToTyped<TtsBudgetedAudio>();
                share = "default";
                shareBudget = budget.Shares.FirstOrDefault(item => item.Name == share);
            }

            if (budget is not null)
            {
                TtsBudgetUsage usage = await TtsBudgetLedger.ReadAsync(
                    _db,
                    broadcasterId,
                    provider,
                    share,
                    _clock.GetUtcNow().UtcDateTime,
                    ct
                );
                if (
                    usage.ProviderUsed + text.Length > budget.MonthlyCharacters
                    || (
                        shareBudget is not null
                        && usage.ShareUsed + text.Length > shareBudget.MonthlyCharacters
                    )
                )
                {
                    reason ??= "budget";
                    continue;
                }
            }

            Result<ITtsProvider> available = await _byokProviders.CreateForChannelAsync(
                broadcasterId,
                provider,
                ct
            );
            if (available.IsFailure)
            {
                if (provider == first && !string.IsNullOrWhiteSpace(providerOverride))
                    return Errors
                        .ValidationFailed($"TTS provider '{provider}' is not configured.")
                        .ToTyped<TtsBudgetedAudio>();
                reason ??= "provider_failure";
                continue;
            }

            string? selectedVoice = await VoiceForProviderAsync(
                provider,
                voiceId,
                available.Value,
                ct
            );
            List<TtsSegment>? selectedSegments = null;
            if (selectedVoice is not null && segments is not null)
            {
                selectedSegments = [];
                foreach (TtsSegment segment in segments)
                {
                    string? segmentVoice = await VoiceForProviderAsync(
                        provider,
                        segment.VoiceId,
                        available.Value,
                        ct
                    );
                    if (segmentVoice is null)
                    {
                        selectedVoice = null;
                        break;
                    }
                    selectedSegments.Add(segment with { VoiceId = segmentVoice });
                }
            }
            if (selectedVoice is null)
            {
                reason ??= "provider_failure";
                continue;
            }

            TtsConfigDto providerConfig = config with { Mode = "byok", DefaultProvider = provider };
            Result<TtsResult> synthesized = await SynthesizeAudioAsync(
                broadcasterId,
                providerConfig,
                text,
                selectedVoice,
                ratePercent,
                pitchPercent,
                selectedSegments,
                ct,
                available.Value
            );
            if (synthesized is { IsSuccess: true, Value.AudioData.Length: > 0 })
                return Result.Success(new TtsBudgetedAudio(synthesized.Value, share, reason));

            await RecordFailedClipAsync(
                NewLedgerRow(
                    broadcasterId,
                    requester,
                    provider,
                    selectedVoice,
                    text,
                    wasCensored,
                    wasModApproved,
                    streamId,
                    0,
                    failed: true
                )
            );
            reason ??= "provider_failure";
        }

        return Result.Failure<TtsBudgetedAudio>(
            "No configured TTS provider has enough budget and working audio for this line.",
            reason == "budget" ? "QUOTA_EXCEEDED" : "SERVICE_UNAVAILABLE"
        );
    }

    /// <summary>
    /// The channel's own provider first (or the clip it already prepared), then the set fallback order. When no
    /// provider makes audio, the failure is the one of the channel's own provider: that is the one to repair.
    /// </summary>
    private async Task<Result<TtsBudgetedAudio>> SynthesizeOrFallBackAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent,
        IReadOnlyList<TtsSegment>? segments,
        TtsRequester requester,
        bool wasCensored,
        bool? wasModApproved,
        Guid? streamId,
        TtsPreparedClip? prepared,
        CancellationToken ct
    )
    {
        long startedAt = _clock.GetTimestamp();
        Result<TtsResult> own = prepared switch
        {
            not null => Result.Success(prepared.Audio),
            null => await SynthesizeAudioAsync(
                broadcasterId,
                config,
                text,
                voiceId,
                ratePercent,
                pitchPercent,
                segments,
                ct
            ),
        };
        if (own is { IsSuccess: true, Value.AudioData.Length: > 0 })
            return Result.Success(new TtsBudgetedAudio(own.Value, "default", FallbackReason: null));

        TtsResult? silent = own.IsSuccess ? own.Value : null;
        if (own.ErrorCode != "BYOK_UNAVAILABLE")
            await RecordFailedClipAsync(
                NewLedgerRow(
                    broadcasterId,
                    requester,
                    silent?.Provider ?? config.DefaultProvider,
                    silent?.VoiceId ?? voiceId,
                    text,
                    wasCensored,
                    wasModApproved,
                    streamId,
                    synthesisMs: prepared?.SynthesisMs ?? ElapsedMs(startedAt),
                    failed: true
                )
            );

        Result<TtsBudgetedAudio> fallback = await SynthesizeBudgetedAsync(
            broadcasterId,
            config,
            text,
            voiceId,
            ratePercent,
            pitchPercent,
            segments,
            requester,
            wasCensored,
            wasModApproved,
            streamId,
            providerOverride: null,
            requestedShare: null,
            ct,
            failedProvider: config.DefaultProvider
        );
        if (fallback.IsSuccess)
            return fallback;

        return silent switch
        {
            null => Result.Failure<TtsBudgetedAudio>(own.ErrorMessage!, own.ErrorCode!),
            _ => Result.Failure<TtsBudgetedAudio>(
                "The TTS provider returned no audio.",
                "SERVICE_UNAVAILABLE"
            ),
        };
    }

    private async Task PublishBudgetWarningsAsync(
        Guid broadcasterId,
        TtsProviderBudgetStatusDto budget,
        string share,
        TtsBudgetUsage before,
        int count,
        CancellationToken ct
    )
    {
        await PublishThresholdsAsync(
            broadcasterId,
            budget.Provider,
            null,
            budget.MonthlyCharacters,
            before.ProviderUsed,
            count,
            ct
        );
        TtsBudgetShareStatusDto? shareBudget = budget.Shares.FirstOrDefault(item =>
            item.Name == share
        );
        if (shareBudget is not null && budget.Shares.Count > 1)
            await PublishThresholdsAsync(
                broadcasterId,
                budget.Provider,
                share,
                shareBudget.MonthlyCharacters,
                before.ShareUsed,
                count,
                ct
            );
    }

    private async Task PublishThresholdsAsync(
        Guid broadcasterId,
        string provider,
        string? share,
        int limit,
        int before,
        int count,
        CancellationToken ct
    )
    {
        foreach (int threshold in new[] { 80, 100 })
        {
            if (
                (long)before * 100 >= (long)limit * threshold
                || (long)(before + count) * 100 < (long)limit * threshold
            )
                continue;
            await _eventBus.PublishAsync(
                new TtsBudgetWarningEvent
                {
                    BroadcasterId = broadcasterId,
                    Provider = provider,
                    Share = share,
                    ThresholdPercent = threshold,
                    MonthlyCharacters = limit,
                    UsedCharacters = before + count,
                },
                ct
            );
        }
    }

    /// <summary>
    /// Routes a passing utterance to server-side synthesis: the audio always comes from the server, never the browser.
    /// Shared by direct dispatch and post-approval so both planes obey the channel's <c>Mode</c>.
    /// Right before either leg, the channel's pronunciation lexicon rewrites the utterance (usernames and
    /// message content alike) — so what is synthesized/pushed is always the lexicon-applied text. The spoken-name
    /// cleaning runs right after it, so a name the override already rewrote is never touched twice.
    /// </summary>
    private async Task<Result<TtsDispatchOutcome>> DispatchAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        string text,
        string voiceId,
        TtsRequester requester,
        bool wasCensored,
        bool? wasModApproved,
        Guid? streamId,
        string? channelEventId,
        double? ratePercent,
        double? pitchPercent,
        IReadOnlyList<TtsSegment>? segments,
        IReadOnlyList<string>? spokenNames,
        CancellationToken ct,
        TtsPreparedClip? prepared = null,
        string? providerOverride = null,
        string? budgetShare = null,
        string? sourceMessageId = null,
        TtsRequestSource? source = null
    )
    {
        // Checked again on the pronounced text: a pronunciation rule changes what is really said.
        string pronouncedText;
        if (segments is not null)
        {
            List<TtsSegment> lexed = [];
            List<string> pronouncedParts = [];
            foreach (TtsSegment segment in segments)
            {
                TtsPronouncedText spoken = await _lexicon.PronounceAsync(
                    broadcasterId,
                    segment.Text,
                    ct
                );
                pronouncedParts.Add(spoken.Text);
                lexed.Add(
                    segment with
                    {
                        Text = _spokenNames.ApplyToText(spoken.Text, spokenNames),
                        Phonemes = SoundsOf(spoken),
                    }
                );
            }
            segments = lexed;
            text = string.Join(' ', lexed.Select(s => s.Text));
            pronouncedText = string.Join(' ', pronouncedParts);
        }
        else
        {
            TtsPronouncedText spoken = await _lexicon.PronounceAsync(broadcasterId, text, ct);
            pronouncedText = spoken.Text;
            text = _spokenNames.ApplyToText(spoken.Text, spokenNames);
            segments = OneBlockWithSounds(text, voiceId, ratePercent, pitchPercent, spoken);
        }
        if (TtsSpeechSafety.Holds(pronouncedText))
            return await PublishRejectAsync(
                broadcasterId,
                requester,
                "bannable_speech",
                TtsSpeechSafety.RefusalMessage,
                "VALIDATION_FAILED",
                ct
            );

        return await (
            SynthesizeStorePlayAsync(
                broadcasterId,
                config,
                text,
                voiceId,
                requester,
                wasCensored,
                wasModApproved,
                streamId,
                channelEventId,
                ratePercent,
                pitchPercent,
                segments,
                ct,
                prepared,
                providerOverride,
                budgetShare,
                sourceMessageId,
                source
            )
        );
    }

    /// <summary>Synthesizes → stores → plays on the overlay → ledgers → emits dispatched. Shared by direct dispatch and approval.</summary>
    private async Task<Result<TtsDispatchOutcome>> SynthesizeStorePlayAsync(
        Guid broadcasterId,
        TtsConfigDto config,
        string text,
        string voiceId,
        TtsRequester requester,
        bool wasCensored,
        bool? wasModApproved,
        Guid? streamId,
        string? channelEventId,
        double? ratePercent,
        double? pitchPercent,
        IReadOnlyList<TtsSegment>? segments,
        CancellationToken ct,
        TtsPreparedClip? prepared,
        string? providerOverride,
        string? budgetShare,
        string? sourceMessageId,
        TtsRequestSource? source
    )
    {
        // The plan's monthly total counts the shared voices only; a byok channel pays its own provider.
        bool metered = config.Mode != "byok";
        if (metered && !await TtsMonthlyAllowance.FitsAsync(_usage, broadcasterId, text.Length, ct))
            return await PublishRejectAsync(
                broadcasterId,
                requester,
                "monthly_limit",
                "This channel has used its TTS characters for this month.",
                "QUOTA_EXCEEDED",
                ct
            );

        TtsResult synth;
        string selectedShare = "default";
        string? fallbackReason;
        long synthesisStartedAt = _clock.GetTimestamp();
        bool matchesPreparation =
            prepared is not null
            && prepared.BroadcasterId == broadcasterId
            && prepared.Text == text
            && prepared.VoiceId == voiceId
            && prepared.Mode == config.Mode
            && prepared.DefaultProvider == config.DefaultProvider
            && prepared.RatePercent == ratePercent
            && prepared.PitchPercent == pitchPercent
            && (
                (segments is null && prepared.Segments is null)
                || (
                    segments is not null
                    && prepared.Segments is not null
                    && segments.SequenceEqual(prepared.Segments)
                )
            );
        if (
            config.ProviderBudgets is { Count: > 0 }
            || !string.IsNullOrWhiteSpace(providerOverride)
        )
        {
            Result<TtsBudgetedAudio> selected = await SynthesizeBudgetedAsync(
                broadcasterId,
                config,
                text,
                voiceId,
                ratePercent,
                pitchPercent,
                segments,
                requester,
                wasCensored,
                wasModApproved,
                streamId,
                providerOverride,
                budgetShare,
                ct
            );
            if (selected.IsFailure)
                return Result.Failure<TtsDispatchOutcome>(
                    selected.ErrorMessage!,
                    selected.ErrorCode!
                );
            synth = selected.Value.Audio;
            selectedShare = selected.Value.Share;
            fallbackReason = selected.Value.FallbackReason;
        }
        else
        {
            Result<TtsBudgetedAudio> spoken = await SynthesizeOrFallBackAsync(
                broadcasterId,
                config,
                text,
                voiceId,
                ratePercent,
                pitchPercent,
                segments,
                requester,
                wasCensored,
                wasModApproved,
                streamId,
                matchesPreparation switch
                {
                    true => prepared,
                    false => null,
                },
                ct
            );
            if (spoken.IsFailure)
                return await PublishRejectAsync(
                    broadcasterId,
                    requester,
                    (spoken.ErrorCode == "BYOK_UNAVAILABLE") switch
                    {
                        true => "byok_unavailable",
                        false => "synthesis_failed",
                    },
                    spoken.ErrorMessage ?? "The TTS provider could not synthesize this utterance.",
                    "SERVICE_UNAVAILABLE",
                    ct
                );
            synth = spoken.Value.Audio;
            fallbackReason = spoken.Value.FallbackReason;
        }

        int synthesisMs = prepared switch
        {
            { } playedClip when ReferenceEquals(synth, playedClip.Audio) => playedClip.SynthesisMs,
            _ => ElapsedMs(synthesisStartedAt),
        };

        string fileName = $"tts-{Guid.CreateVersion7():n}.mp3";
        using (MemoryStream audio = new(synth.AudioData))
        {
            // Stored for the usage/audit trail (moderation review of what was said) — playback itself does NOT
            // depend on this or on any server-hosted URL (see below), so a store failure here never blocks speech.
            await _audioStore.PutAsync(broadcasterId, fileName, audio, "audio/mpeg", ct);
        }

        // Reverted to the inline data: URI (2026-08-27) after the URL-based delivery 404'd live: the storage
        // key is "{broadcasterId:N}/{fileName}", GetPlaybackUrlAsync Uri.EscapeDataString's it whole (encoding
        // the '/' as %2F), and ASP.NET Core's routing deliberately never decodes %2F back into a path segment
        // for the `stream/{*storageKey}` catch-all — the server was asked to open a file literally named with
        // %2F in it and 404'd every time. That is a real, fixable bug in the URL path, but the data: URI has
        // no such failure mode (no host/scheme/route resolution at all, and CSP already allows it) — it is
        // also how the legacy bot delivered speech (NoMercyBot.TTSService audioBase64). Whether a data: URI
        // can itself be corrupted/truncated in transit was a theory, never confirmed with a captured payload;
        // do not re-decide this again without hard evidence either way.
        string dataUri = $"data:audio/mpeg;base64,{Convert.ToBase64String(synth.AudioData)}";

        TtsUsageRecord usage = NewLedgerRow(
            broadcasterId,
            requester,
            synth.Provider,
            synth.VoiceId,
            text,
            wasCensored,
            wasModApproved,
            streamId,
            synthesisMs,
            failed: false
        );
        usage.Share = selectedShare;
        usage.FallbackReason = fallbackReason;
        TtsProviderBudgetStatusDto? selectedBudget = config.ProviderBudgets?.FirstOrDefault(b =>
            b.Provider == synth.Provider
        );
        TtsBudgetUsage? beforeUsage = (selectedBudget is null) switch
        {
            true => null,
            false => await TtsBudgetLedger.ReadAsync(
                _db,
                broadcasterId,
                synth.Provider,
                selectedShare,
                _clock.GetUtcNow().UtcDateTime,
                ct
            ),
        };
        _db.TtsUsageRecords.Add(usage);
        await _db.SaveChangesAsync(ct);
        if (selectedBudget is not null && beforeUsage is not null)
            await PublishBudgetWarningsAsync(
                broadcasterId,
                selectedBudget,
                selectedShare,
                beforeUsage,
                text.Length,
                ct
            );
        if (metered)
            await TtsMonthlyAllowance.RecordAsync(_usage, broadcasterId, text.Length, ct);

        await PublishLineAsync(
            new TtsUtteranceDispatchedEvent
            {
                BroadcasterId = broadcasterId,
                Text = text,
                VoiceId = synth.VoiceId,
                Provider = synth.Provider,
                CharacterCount = text.Length,
                DurationMs = synth.DurationMs,
                RequestedByTwitchUserId = requester.UserId,
                RequesterPlatform = requester.Platform,
                DispatchMode = config.Mode == "byok" ? "byok" : "self_host",
                ContentHash = null,
                AudioUrl = dataUri,
                ChannelEventId = channelEventId,
                UsageRecordId = usage.Id,
                SourceMessageId = sourceMessageId,
                OriginChannelId = requester.OriginChannelId,
            },
            usage.Id,
            source,
            ct
        );

        return Result.Success(
            new TtsDispatchOutcome(
                TtsDispatchDisposition.Dispatched,
                synth.VoiceId,
                synth.Provider,
                text.Length,
                synth.DurationMs,
                dataUri
            )
        );
    }

    // Case-insensitive catalogue lookup — mirrors TtsConfigService.VoiceExistsAsync (tts.md §6.2): "en-US-AriaNeural"
    // and "en-us-arianeural" are the same voice. Used to honestly reject a caller-supplied VoiceIdOverride that
    // doesn't name a real voice, instead of silently dispatching under a voice id nobody actually spoke as.
    private async Task<bool> VoiceExistsAsync(string voiceId, CancellationToken ct)
    {
        string idLower = voiceId.ToLower();
        if (await _db.TtsVoices.AnyAsync(v => v.Id.ToLower() == idLower, ct))
            return true;
        if (await _db.TtsVoices.AnyAsync(ct))
            return false; // catalogue present but no match
        IReadOnlyList<TtsVoiceInfo> providerVoices = await _tts.GetAvailableVoicesAsync(ct);
        return providerVoices.Any(v =>
            string.Equals(v.Id, voiceId, StringComparison.OrdinalIgnoreCase)
        );
    }

    /// <summary>Best-effort provider for a voice from the catalogue (informational for the queue entry).</summary>
    private async Task<string> ResolveProviderAsync(string voiceId, CancellationToken ct)
    {
        string idLower = voiceId.ToLower();
        string? provider = await _db
            .TtsVoices.Where(v => v.Id.ToLower() == idLower)
            .Select(v => v.Provider)
            .FirstOrDefaultAsync(ct);
        return provider ?? string.Empty;
    }

    private int ElapsedMs(long startedAt) =>
        (int)Math.Min(_clock.GetElapsedTime(startedAt).TotalMilliseconds, int.MaxValue);

    private TtsUsageRecord NewLedgerRow(
        Guid broadcasterId,
        TtsRequester requester,
        string provider,
        string voiceId,
        string text,
        bool wasCensored,
        bool? wasModApproved,
        Guid? streamId,
        int synthesisMs,
        bool failed
    ) =>
        new()
        {
            BroadcasterId = broadcasterId,
            UserId = requester.UserId,
            RequesterPlatform = requester.Platform,
            CharacterCount = text.Length,
            Provider = provider,
            VoiceId = voiceId,
            Text = text,
            WasCensored = wasCensored,
            WasModApproved = wasModApproved,
            StreamId = streamId,
            SynthesisMs = synthesisMs,
            Failed = failed,
            OccurredAt = _clock.GetUtcNow().UtcDateTime,
        };

    /// <summary>
    /// Ledgers a clip that never played, with the time spent until it failed, so the admin diagnostics can show
    /// slow and failing providers. It is saved with <see cref="CancellationToken.None"/>: a timeout cancels the
    /// request token, and that is exactly the failure this row has to survive.
    /// </summary>
    private async Task RecordFailedClipAsync(TtsUsageRecord failedClip)
    {
        _db.TtsUsageRecords.Add(failedClip);
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// True when a viewer's own TTS request lands inside the channel's cooldown after that viewer's last spoken
    /// message. The ledger (<see cref="TtsUsageRecord"/>) is the clock, so the window survives a restart and needs
    /// no extra state. Bot speech, a paid request (<see cref="TtsSpeakRequest.AlreadyPaid"/>), an unknown
    /// requester and a cooldown of 0 are never throttled.
    /// </summary>
    private async Task<bool> IsOnCooldownAsync(
        TtsSpeakRequest request,
        int cooldownSeconds,
        CancellationToken ct
    )
    {
        if (
            request.Speaker != TtsSpeaker.Viewer
            || request.AlreadyPaid
            || cooldownSeconds <= 0
            || string.IsNullOrWhiteSpace(request.RequestedByTwitchUserId)
        )
            return false;

        DateTime windowStart = _clock.GetUtcNow().UtcDateTime.AddSeconds(-cooldownSeconds);
        return await _db.TtsUsageRecords.AnyAsync(
            u =>
                u.BroadcasterId == request.BroadcasterId
                && u.RequesterPlatform == request.RequesterPlatform
                && u.UserId == request.RequestedByTwitchUserId
                && !u.Failed
                && u.OccurredAt > windowStart,
            ct
        );
    }

    /// <summary>Per-viewer voice → explicit override → channel default → first available.</summary>
    /// <summary>
    /// Ranks a caller's chat standing against the channel's <c>MinPermission</c> floor. Both vocabularies are
    /// mapped onto one ladder: the floor speaks in groups (<c>subscribers</c>, <c>moderators</c>) while the
    /// caller arrives as a single <see cref="ChatRole"/> token (<c>subscriber</c>, <c>lead_moderator</c>, …),
    /// and every token above the floor clears it.
    /// </summary>
    private static bool MeetsStandingFloor(string? standing, string? floor) =>
        StandingRank(standing) >= FloorRank(floor);

    private static int StandingRank(string? standing) =>
        (standing ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "broadcaster" => 5,
            "editor" or "lead_moderator" or "moderator" => 4,
            "artist" or "vip" => 3,
            "subscriber" => 2,
            _ => 1,
        };

    private static int FloorRank(string? floor) =>
        (floor ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "broadcaster" => 5,
            "moderators" or "moderator" => 4,
            "vip" => 3,
            "subscribers" or "subscriber" => 2,
            _ => 1,
        };

    public async Task<string?> ResolveVoiceAsync(
        Guid broadcasterId,
        string requestedByTwitchUserId,
        string? voiceIdOverride,
        TtsSpeaker speaker = TtsSpeaker.Bot,
        CancellationToken ct = default
    )
    {
        Result<TtsConfigDto> configResult = await _config.GetConfigAsync(broadcasterId, ct);
        if (configResult.IsFailure)
            return null;

        string? voiceId = await ResolveVoiceAsync(
            broadcasterId,
            new(requestedByTwitchUserId, AuthEnums.Platform.Twitch),
            voiceIdOverride,
            configResult.Value,
            assignVoiceIfMissing: false,
            speaker,
            ct
        );
        if (string.IsNullOrWhiteSpace(voiceId))
            return null;
        if (!string.IsNullOrWhiteSpace(voiceIdOverride) && !await VoiceExistsAsync(voiceId, ct))
            return null;
        return voiceId;
    }

    private async Task<string?> ResolveVoiceAsync(
        Guid broadcasterId,
        TtsRequester requester,
        string? voiceIdOverride,
        TtsConfigDto config,
        bool assignVoiceIfMissing,
        TtsSpeaker speaker,
        CancellationToken ct
    )
    {
        if (!string.IsNullOrWhiteSpace(voiceIdOverride))
            return voiceIdOverride;

        if (speaker == TtsSpeaker.Viewer && !string.IsNullOrWhiteSpace(requester.UserId))
        {
            string? userVoice = await SavedVoiceAsync(broadcasterId, requester, ct);
            if (!string.IsNullOrWhiteSpace(userVoice))
                return userVoice;

            if (assignVoiceIfMissing)
            {
                string? assigned = await AssignFirstVoiceAsync(
                    broadcasterId,
                    requester,
                    config.DefaultProvider,
                    ct
                );
                if (!string.IsNullOrWhiteSpace(assigned))
                    return assigned;
            }
        }

        if (!string.IsNullOrWhiteSpace(config.DefaultVoiceId))
            return config.DefaultVoiceId;

        IReadOnlyList<TtsVoiceInfo> voices = await _tts.GetAvailableVoicesAsync(ct);
        return voices.Count > 0 ? voices[0].Id : null;
    }

    /// <summary>
    /// A viewer with no saved voice gets a random English or multilingual voice of the channel's provider,
    /// preferring one that fits their pronouns (<see cref="TtsFirstVoicePicker"/>), and it is saved as theirs
    /// so every later line sounds the same (the old bot did this). Null when the catalogue holds no eligible
    /// voice for the provider: the channel default speaks and nothing is saved. When two lines race, the
    /// unique (channel, viewer) index lets one row win and both lines use the winner.
    /// </summary>
    private async Task<string?> AssignFirstVoiceAsync(
        Guid broadcasterId,
        TtsRequester requester,
        string voiceProvider,
        CancellationToken ct
    )
    {
        string providerLower = voiceProvider.ToLower();
        List<TtsVoice> catalogue = await _db
            .TtsVoices.Where(v => v.Provider.ToLower() == providerLower)
            .ToListAsync(ct);
        User? viewer = await _db.UsersOnPlatform(requester.Platform, requester.UserId)
            .Include(u => u.Pronoun)
            .Include(u => u.AltPronoun)
            .FirstOrDefaultAsync(ct);

        string? chosen = TtsFirstVoicePicker.Pick(
            catalogue,
            viewer?.Pronoun,
            viewer?.AltPronoun,
            _random
        );
        if (chosen is null)
            return null;

        UserTtsVoice row = new()
        {
            BroadcasterId = broadcasterId,
            Provider = requester.Platform,
            UserId = requester.UserId,
            VoiceId = chosen,
        };
        _db.UserTtsVoices.Add(row);
        try
        {
            await _db.SaveChangesAsync(ct);
            return chosen;
        }
        catch (DbUpdateException)
        {
            _db.UserTtsVoices.Remove(row);
            return await SavedVoiceAsync(broadcasterId, requester, ct);
        }
    }

    private async Task<string?> SavedVoiceAsync(
        Guid broadcasterId,
        TtsRequester requester,
        CancellationToken ct
    ) =>
        (
            await SavedViewerVoice.FindAsync(
                _db,
                broadcasterId,
                requester.Platform,
                requester.UserId,
                ct
            )
        )?.VoiceId;

    private static TtsRequester RequesterOf(TtsSpeakRequest request) =>
        new(request.RequestedByTwitchUserId, request.RequesterPlatform, request.OriginChannelId);

    /// <summary>
    /// A held line keeps the platform it came from, not the chat: the streamer's oldest channel on that platform.
    /// </summary>
    private async Task<Guid?> OriginOfAsync(TtsApprovalQueueEntry entry, CancellationToken ct)
    {
        if (entry.RequesterPlatform == AuthEnums.Platform.Twitch)
            return null;

        List<Guid> channelIds = await ConfigOwner.ChannelsRunningAsync(
            _db,
            entry.BroadcasterId,
            ct
        );
        return await _db
            .Channels.Where(channel =>
                channelIds.Contains(channel.Id) && channel.Provider == entry.RequesterPlatform
            )
            .OrderBy(channel => channel.CreatedAt)
            .Select(channel => (Guid?)channel.Id)
            .FirstOrDefaultAsync(ct);
    }

    private Task<Result<TtsDispatchOutcome>> RejectRequestAsync(
        TtsSpeakRequest request,
        string reason,
        string message,
        string errorCode,
        CancellationToken ct
    ) =>
        PublishRejectAsync(
            request.BroadcasterId,
            RequesterOf(request),
            reason,
            message,
            errorCode,
            ct
        );

    private async Task<Result<TtsDispatchOutcome>> PublishRejectAsync(
        Guid broadcasterId,
        TtsRequester requester,
        string reason,
        string message,
        string errorCode,
        CancellationToken ct
    )
    {
        await _eventBus.PublishAsync(
            new TtsUtteranceRejectedEvent
            {
                BroadcasterId = broadcasterId,
                Reason = reason,
                RequestedByTwitchUserId = requester.UserId,
                RequesterPlatform = requester.Platform,
            },
            ct
        );
        return Result.Failure<TtsDispatchOutcome>(message, errorCode);
    }
}
