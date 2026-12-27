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

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Tts.Interfaces;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Application-level TTS service that:
/// - Routes synthesis requests to the appropriate ITtsProvider
/// - Caches synthesized audio by content hash to avoid redundant API calls
/// - Falls back to EdgeTtsProvider if the primary provider fails
/// </summary>
public sealed class TtsService : ITtsService
{
    private readonly IEnumerable<ITtsProvider> _providers;
    private readonly ILogger<TtsService> _logger;

    // In-memory cache: contentHash → audio bytes
    // Production: replace with file cache per spec (TTS_CACHE_PATH)
    private const int CacheCapacity = 200;
    private readonly TtsClipCache _cache = new(CacheCapacity);
    private readonly Lock _cacheLock = new();

    public TtsService(IEnumerable<ITtsProvider> providers, ILogger<TtsService> logger)
    {
        _providers = providers;
        _logger = logger;
    }

    public async Task<TtsResult> SynthesizeAsync(
        string text,
        string voiceId,
        double? ratePercent = null,
        double? pitchPercent = null,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(text))
            return new([], 0, voiceId, "none");

        // Prosody overrides are a per-call flourish, never a cached property of the (text, voiceId) pair —
        // folding them into the cache key keeps a rate/pitch-tweaked utterance from being served back for a
        // later plain-default request (or vice versa) that happens to share the same text and voice.
        string cacheKey = BuildCacheKey(text, voiceId, ratePercent, pitchPercent);

        TtsResult? held = ReadCache(cacheKey, voiceId);
        if (held is not null)
            return held;

        // Determine provider by voice prefix
        ITtsProvider provider = ResolveProvider(voiceId);

        TtsSynthesisResult? result = null;
        try
        {
            result = await provider.SynthesizeAsync(text, voiceId, ratePercent, pitchPercent, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "TTS synthesis failed for voice {VoiceId}", voiceId);
        }

        if (NeedsFallback(provider, result))
        {
            // Fall back to Edge TTS — retry the SAME requested voice id first (Edge shares Azure's neural-voice
            // naming, so it often just works); only when Edge itself has no such voice does it fall through to
            // whatever the Edge catalogue actually lists first. No baked-in favourite voice.
            EdgeTtsProvider? edgeProvider = _providers.OfType<EdgeTtsProvider>().FirstOrDefault();
            if (edgeProvider is null)
                return new([], 0, voiceId, "error");

            result = await RetryThenFirstAvailableAsync(
                edgeProvider,
                text,
                voiceId,
                ratePercent,
                pitchPercent,
                ct
            );
        }

        // A stand-in voice is never kept under the requested one: the next call asks for the real voice again.
        if (result.AudioData.Length > 0 && result.VoiceId == voiceId)
        {
            lock (_cacheLock)
            {
                _cache.Set(cacheKey, result.AudioData);
            }
        }

        return new(result.AudioData, result.DurationMs, voiceId, result.Provider);
    }

    public TtsResult? FindCached(string text, string voiceId) =>
        ReadCache(BuildCacheKey(text, voiceId, null, null), voiceId);

    public async Task<TtsResult> SynthesizeSegmentsAsync(
        IReadOnlyList<TtsSegment> segments,
        CancellationToken ct = default
    )
    {
        string firstVoice = segments[0].VoiceId;
        if (segments.All(s => string.IsNullOrWhiteSpace(s.Text)))
            return new([], 0, firstVoice, "none");

        // Every part of the clip (voice, prosody, silence) is part of its identity, so a re-spoken sequence is
        // served from the cache and a changed pause or voice never is.
        string cacheKey = BuildSegmentsCacheKey(segments);
        lock (_cacheLock)
        {
            if (_cache.TryGet(cacheKey, out byte[]? cached))
            {
                _logger.LogDebug("TTS cache hit for a {Count}-segment utterance", segments.Count);
                return new(
                    cached,
                    Mp3Duration.ToMilliseconds(cached, 48),
                    firstVoice,
                    "edge-cached"
                );
            }
        }

        ITtsProvider provider = ResolveProvider(firstVoice);
        TtsSynthesisResult? result = null;
        try
        {
            result = await provider.SynthesizeSegmentsAsync(segments, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "TTS segment synthesis failed for voice {VoiceId}", firstVoice);
        }

        if (NeedsFallback(provider, result))
        {
            EdgeTtsProvider? edgeProvider = _providers.OfType<EdgeTtsProvider>().FirstOrDefault();
            if (edgeProvider is null)
                return new([], 0, firstVoice, "error");
            result = await edgeProvider.SynthesizeSegmentsAsync(segments, ct);
        }

        if (result.AudioData.Length > 0 && result.VoiceId == firstVoice)
        {
            lock (_cacheLock)
            {
                _cache.Set(cacheKey, result.AudioData);
            }
        }

        return new(result.AudioData, result.DurationMs, firstVoice, result.Provider);
    }

    public async Task<IReadOnlyList<TtsVoiceInfo>> GetAvailableVoicesAsync(
        CancellationToken ct = default
    )
    {
        List<TtsVoiceInfo> allVoices = [];

        foreach (ITtsProvider provider in _providers)
        {
            try
            {
                IReadOnlyList<TtsVoiceInfo> voices = await provider.GetVoicesAsync(ct);
                allVoices.AddRange(voices);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "TTS provider {Provider} failed to return voices",
                    provider.GetType().Name
                );
            }
        }

        return allVoices;
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private TtsResult? ReadCache(string cacheKey, string voiceId)
    {
        lock (_cacheLock)
        {
            if (!_cache.TryGet(cacheKey, out byte[]? cached))
                return null;

            _logger.LogDebug("TTS cache hit for voice {VoiceId}", voiceId);
            int cachedDurationMs = (int)(cached.Length / 16.0 * 1000.0 / 1024.0);
            return new(cached, cachedDurationMs, voiceId, "edge-cached");
        }
    }

    // A voice service reports a refused or failed request as an empty clip, not as an exception. Edge is the
    // fallback itself and already retries, so its empty answer stands.
    private static bool NeedsFallback(
        ITtsProvider provider,
        [NotNullWhen(false)] TtsSynthesisResult? result
    ) => result is null || (result.AudioData.Length == 0 && provider is not EdgeTtsProvider);

    // internal (not private): InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired for exactly
    // this seam — TtsServiceTests asserts the keyless-provider-preference decision directly, without triggering
    // a real network call through a concrete BYOK provider.
    internal ITtsProvider ResolveProvider(string voiceId)
    {
        // Voice ID naming convention: provider prefix
        // Azure: "en-US-AriaNeural" (Neural voices)
        // ElevenLabs: UUID-formatted voice IDs
        //
        // Both BYOK providers (Azure, ElevenLabs) are registered in DI regardless of whether an operator/channel
        // has actually configured a key (shared operator config) — IsConfigured gates the choice so a keyless
        // BYOK provider is never preferred over the keyless-by-design Edge provider, which would otherwise
        // silently synthesize empty audio (tts.md §6.2: no keyless-Azure preference).

        // ElevenLabs: UUIDs (8-4-4-4-12 format)
        if (Guid.TryParse(voiceId, out _))
        {
            ElevenLabsTtsProvider? elevenlabs = _providers
                .OfType<ElevenLabsTtsProvider>()
                .FirstOrDefault(p => p.IsConfigured);
            if (elevenlabs is not null)
                return elevenlabs;
        }

        // Azure configured separately per BYOK
        AzureTtsProvider? azure = _providers
            .OfType<AzureTtsProvider>()
            .FirstOrDefault(p => p.IsConfigured);
        if (azure is not null)
            return azure;

        // Default: Edge TTS (free, always configured)
        EdgeTtsProvider? edge = _providers.OfType<EdgeTtsProvider>().FirstOrDefault();
        if (edge is not null)
            return edge;

        return _providers.First();
    }

    // internal (not private): InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired for exactly
    // this seam — parameterized over ITtsProvider (not the concrete EdgeTtsProvider) so TtsServiceTests can
    // prove the fallback never bakes in a favourite voice, without driving a real network call. Retries the
    // originally requested voice id first (the fallback provider often supports the same id), then falls
    // through to whatever that provider's own catalogue actually lists first.
    internal static async Task<TtsSynthesisResult> RetryThenFirstAvailableAsync(
        ITtsProvider provider,
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent,
        CancellationToken ct
    )
    {
        TtsSynthesisResult result = await provider.SynthesizeAsync(
            text,
            voiceId,
            ratePercent,
            pitchPercent,
            ct
        );
        if (result.AudioData.Length > 0)
            return result;

        IReadOnlyList<TtsVoiceInfo> voices = await provider.GetVoicesAsync(ct);
        return (voices.Count > 0) switch
        {
            true => await provider.SynthesizeAsync(
                text,
                voices[0].Id,
                ratePercent,
                pitchPercent,
                ct
            ),
            false => result,
        };
    }

    private static string BuildSegmentsCacheKey(IReadOnlyList<TtsSegment> segments)
    {
        string key = string.Join(
            "\n",
            segments.Select(s =>
                $"{s.Text}|{s.VoiceId}|{s.RatePercent}|{s.PitchPercent}|{s.BreakAfterMs}|{s.VolumePercent}|{s.Stressed}|{s.Style}|{s.SayAs}|{string.Join(',', (s.Phonemes ?? []).Select(p => $"{p.Spoken}={p.Ipa}"))}"
            )
        );
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24];
    }

    private static string BuildCacheKey(
        string text,
        string voiceId,
        double? ratePercent,
        double? pitchPercent
    )
    {
        string key = $"{text}|{voiceId}|{ratePercent}|{pitchPercent}";
        byte[] bytes = Encoding.UTF8.GetBytes(key);
        return Convert.ToHexString(SHA256.HashData(bytes))[..24];
    }
}
