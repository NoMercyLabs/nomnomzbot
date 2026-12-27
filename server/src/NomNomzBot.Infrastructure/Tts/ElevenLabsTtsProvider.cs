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

using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// ElevenLabs TTS provider stub (BYOK).
/// Requires ELEVENLABS_API_KEY configuration.
/// </summary>
public sealed class ElevenLabsTtsProvider : ITtsProvider
{
    private const string ProviderName = "elevenlabs";
    private const string ApiBase = "https://api.elevenlabs.io/v1";

    private readonly HttpClient _http;
    private readonly ILogger<ElevenLabsTtsProvider> _logger;
    private readonly string? _apiKey;

    /// <summary>False when no BYOK API key is configured — the provider is registered in DI regardless (shared
    /// operator config), but must never be preferred over a keyless provider that can actually speak.</summary>
    public bool IsConfigured => !string.IsNullOrEmpty(_apiKey);

    public ElevenLabsTtsProvider(
        IHttpClientFactory httpClientFactory,
        ILogger<ElevenLabsTtsProvider> logger,
        string? apiKey
    )
    {
        _http = httpClientFactory.CreateClient("elevenlabs-tts");
        _logger = logger;
        _apiKey = apiKey;
    }

    // ElevenLabs supports speed for this model; pitch and volume have no matching voice setting.
    public async Task<TtsSynthesisResult> SynthesizeAsync(
        string text,
        string voiceId,
        double? ratePercent = null,
        double? pitchPercent = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(_apiKey))
        {
            _logger.LogDebug("ElevenLabs TTS: No API key configured");
            return EmptyResult(voiceId);
        }

        string url = $"{ApiBase}/text-to-speech/{voiceId}";
        string body = JsonSerializer.Serialize(
            new
            {
                text,
                model_id = "eleven_multilingual_v2",
                voice_settings = new
                {
                    stability = 0.5,
                    similarity_boost = 0.75,
                    speed = Math.Clamp(1 + (ratePercent ?? 0) / 100, 0.7, 1.2),
                },
            }
        );

        HttpRequestMessage request = new(HttpMethod.Post, url);
        request.Headers.Add("xi-api-key", _apiKey);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("ElevenLabs TTS: Request failed {Status}", response.StatusCode);
                return EmptyResult(voiceId);
            }

            byte[] audioData = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            // No output_format is requested, so ElevenLabs answers its default (mp3_44100_128).
            int durationMs = Mp3Duration.ToMilliseconds(audioData, 128);
            string hash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(text + voiceId))
            )[..16];

            return new()
            {
                AudioData = audioData,
                DurationMs = durationMs,
                Provider = ProviderName,
                VoiceId = voiceId,
                ContentHash = hash,
            };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "ElevenLabs TTS: Synthesis failed");
            return EmptyResult(voiceId);
        }
    }

    // ElevenLabs has no SSML: no pitch, volume, stress or pause; only the rate is sent, as the voice speed. So
    // the blocks of one voice and speed that follow each other are spoken as one text in one call (a sentence cut
    // into blocks stays one sentence), each change of voice or speed is its own call, and the mp3 bytes are joined
    // into one clip. A pause is not rendered. One failed call fails the whole clip — a half-spoken sentence is
    // worse than a clear "no audio" rejection.
    public async Task<TtsSynthesisResult> SynthesizeSegmentsAsync(
        IReadOnlyList<TtsSegment> segments,
        CancellationToken cancellationToken = default
    )
    {
        string firstVoice = segments[0].VoiceId;
        using MemoryStream joined = new();
        foreach ((string voiceId, string text, double? rate) in SpeedRuns(segments))
        {
            TtsSynthesisResult part = await SynthesizeAsync(
                text,
                voiceId,
                ratePercent: rate,
                cancellationToken: cancellationToken
            );
            if (part.AudioData.Length == 0)
                return EmptyResult(firstVoice);
            joined.Write(part.AudioData);
        }

        byte[] audioData = joined.ToArray();
        string hash = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    string.Join('\n', segments.Select(s => s.Text + s.VoiceId)) + firstVoice
                )
            )
        )[..16];
        return new()
        {
            AudioData = audioData,
            DurationMs = Mp3Duration.ToMilliseconds(audioData, 128),
            Provider = ProviderName,
            VoiceId = firstVoice,
            ContentHash = hash,
        };
    }

    /// <summary>The blocks as one text per run of consecutive blocks that share a voice.</summary>
    internal static List<(string VoiceId, string Text)> VoiceRuns(
        IReadOnlyList<TtsSegment> segments
    )
    {
        List<(string VoiceId, string Text)> runs = [];
        foreach (TtsSegment block in segments)
            if (runs.Count > 0 && runs[^1].VoiceId == block.VoiceId)
                runs[^1] = (block.VoiceId, $"{runs[^1].Text} {TtsSegmentSpeech.PlainText(block)}");
            else
                runs.Add((block.VoiceId, TtsSegmentSpeech.PlainText(block)));

        return runs;
    }

    private static List<(string VoiceId, string Text, double? Rate)> SpeedRuns(
        IReadOnlyList<TtsSegment> segments
    )
    {
        List<(string VoiceId, string Text, double? Rate)> runs = [];
        foreach (TtsSegment segment in segments)
        {
            TtsSegment spoken = TtsSegmentSpeech.Approximate(segment);
            string text = TtsSegmentSpeech.PlainText(segment);
            if (
                runs.Count > 0
                && runs[^1].VoiceId == segment.VoiceId
                && runs[^1].Rate == spoken.RatePercent
            )
                runs[^1] = (segment.VoiceId, $"{runs[^1].Text} {text}", spoken.RatePercent);
            else
                runs.Add((segment.VoiceId, text, spoken.RatePercent));
        }
        return runs;
    }

    public async Task<IReadOnlyList<TtsVoiceInfo>> GetVoicesAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(_apiKey))
            return [];

        HttpRequestMessage request = new(HttpMethod.Get, $"{ApiBase}/voices");
        request.Headers.Add("xi-api-key", _apiKey);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return [];

            ElevenLabsVoicesResponse? data =
                await response.Content.ReadFromJsonAsync<ElevenLabsVoicesResponse>(
                    ProviderJson.Web,
                    cancellationToken: cancellationToken
                );

            return data?.Voices?.Select(MapVoice).ToList() ?? [];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "ElevenLabs TTS: Failed to fetch voices");
            return [];
        }
    }

    // Maps one ElevenLabs voice onto the catalogue shape, capturing the metadata the adapter used to discard:
    // preview_url, the top-level description, and the label model (accent / age / gender / use-case → tags).
    private static TtsVoiceInfo MapVoice(ElevenLabsVoice v)
    {
        Dictionary<string, string> labels = v.Labels ?? new(StringComparer.OrdinalIgnoreCase);
        string? useCase =
            labels.GetValueOrDefault("use_case") ?? labels.GetValueOrDefault("use case");

        return new()
        {
            Id = v.VoiceId,
            Name = v.Name,
            DisplayName = v.Name,
            Locale = "en-US",
            Gender = labels.GetValueOrDefault("gender") ?? "unknown",
            Provider = ProviderName,
            Accent = labels.GetValueOrDefault("accent"),
            Age = labels.GetValueOrDefault("age"),
            Description = string.IsNullOrWhiteSpace(v.Description) switch
            {
                true => labels.GetValueOrDefault("description"),
                false => v.Description,
            },
            PreviewUrl = v.PreviewUrl,
            Tags = string.IsNullOrWhiteSpace(useCase) ? null : [useCase],
        };
    }

    private static TtsSynthesisResult EmptyResult(string voiceId) =>
        new()
        {
            AudioData = [],
            DurationMs = 0,
            Provider = ProviderName,
            VoiceId = voiceId,
            ContentHash = string.Empty,
        };

    private sealed class ElevenLabsVoicesResponse
    {
        [JsonPropertyName("voices")]
        public List<ElevenLabsVoice>? Voices { get; set; }
    }

    private sealed class ElevenLabsVoice
    {
        [JsonPropertyName("voice_id")]
        public string VoiceId { get; set; } = null!;

        [JsonPropertyName("name")]
        public string Name { get; set; } = null!;

        [JsonPropertyName("labels")]
        public Dictionary<string, string>? Labels { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("preview_url")]
        public string? PreviewUrl { get; set; }
    }
}
