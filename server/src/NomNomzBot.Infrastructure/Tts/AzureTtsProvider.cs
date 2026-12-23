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

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Json;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Azure Cognitive Services Text-to-Speech provider (BYOK).
/// Requires AZURE_TTS_KEY and AZURE_TTS_REGION configuration.
/// Stored in Configuration table for runtime updates.
/// </summary>
public sealed class AzureTtsProvider : ITtsProvider
{
    private const string ProviderName = "azure";

    private readonly HttpClient _http;
    private readonly ILogger<AzureTtsProvider> _logger;
    private readonly string? _apiKey;
    private readonly string? _region;
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _stylesByVoice = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>False without an API key or with a region that is no region name — the provider is registered in
    /// DI regardless (shared operator config), but must never be preferred over a keyless provider.</summary>
    [MemberNotNullWhen(true, nameof(_apiKey), nameof(_region))]
    public bool IsConfigured => !string.IsNullOrEmpty(_apiKey) && _region is not null;

    public AzureTtsProvider(
        IHttpClientFactory httpClientFactory,
        ILogger<AzureTtsProvider> logger,
        string? apiKey,
        string? region = "westeurope"
    )
    {
        _http = httpClientFactory.CreateClient("azure-tts");
        _logger = logger;
        _apiKey = apiKey;
        // The only place the address gets its host name from.
        _region = TtsConfigOptions.AzureRegionName(region);
    }

    public Task<TtsSynthesisResult> SynthesizeAsync(
        string text,
        string voiceId,
        double? ratePercent = null,
        double? pitchPercent = null,
        CancellationToken cancellationToken = default
    ) =>
        SynthesizeSsmlAsync(
            BuildSsml(text, voiceId, ratePercent, pitchPercent),
            text,
            voiceId,
            cancellationToken
        );

    public async Task<TtsSynthesisResult> SynthesizeSegmentsAsync(
        IReadOnlyList<TtsSegment> segments,
        CancellationToken cancellationToken = default
    )
    {
        if (segments.Any(s => s.Style is not null) && _stylesByVoice.IsEmpty)
            await GetVoicesAsync(cancellationToken);

        string hashSource = string.Join(
            '\n',
            segments.Select(s => s.Text + s.VoiceId + s.BreakAfterMs)
        );
        string ssml = BuildSsml(segments, _stylesByVoice);
        bool hasExpression =
            ssml.Contains("<mstts:express-as", StringComparison.Ordinal)
            || ssml.Contains("<say-as", StringComparison.Ordinal);
        TtsSynthesisResult spoken = await SynthesizeSsmlAsync(
            ssml,
            hashSource,
            segments[0].VoiceId,
            cancellationToken
        );
        if (spoken.AudioData.Length > 0)
            return spoken;

        if (hasExpression)
        {
            _logger.LogWarning("Azure TTS: no audio with style or say-as, retrying without them");
            segments = [.. segments.Select(s => s with { Style = null, SayAs = null })];
            spoken = await SynthesizeSsmlAsync(
                BuildSsml(segments, _stylesByVoice),
                hashSource,
                segments[0].VoiceId,
                cancellationToken
            );
        }
        if (spoken.AudioData.Length > 0 || !segments.Any(s => s.Phonemes is { Count: > 0 }))
            return spoken;

        // Azure refuses the whole request for one phone it does not know (HTTP 400, its docs). The line is
        // spoken again with the plain words, so a wrong IPA entry never silences a line.
        _logger.LogWarning("Azure TTS: no audio with the IPA sounds, speaking the plain words");
        return await SynthesizeSsmlAsync(
            BuildSsml([.. segments.Select(s => s with { Phonemes = null })]),
            hashSource,
            segments[0].VoiceId,
            cancellationToken
        );
    }

    private async Task<TtsSynthesisResult> SynthesizeSsmlAsync(
        string ssml,
        string hashSource,
        string voiceId,
        CancellationToken cancellationToken
    )
    {
        if (!IsConfigured)
        {
            _logger.LogDebug("Azure TTS: Not set up, returning empty result");
            return EmptyResult(voiceId);
        }

        string url = $"https://{_region}.tts.speech.microsoft.com/cognitiveservices/v1";

        HttpRequestMessage request = new(HttpMethod.Post, url);
        request.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);
        request.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-48kbitrate-mono-mp3");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Azure TTS: Request failed {Status}", response.StatusCode);
                return EmptyResult(voiceId);
            }

            byte[] audioData = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            // The length comes from the MP3 frame headers; 48 kbit/s is the rate requested above.
            int durationMs = Mp3Duration.ToMilliseconds(audioData, 48);

            string hash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(hashSource + voiceId))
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
            _logger.LogError(ex, "Azure TTS: Synthesis failed");
            return EmptyResult(voiceId);
        }
    }

    public async Task<IReadOnlyList<TtsVoiceInfo>> GetVoicesAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (!IsConfigured)
            return [];

        string url = $"https://{_region}.tts.speech.microsoft.com/cognitiveservices/voices/list";
        HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return [];

            List<AzureVoice>? voices = await response.Content.ReadFromJsonAsync<List<AzureVoice>>(
                ProviderJson.Web,
                cancellationToken: cancellationToken
            );
            if (voices is null)
                return [];

            foreach (AzureVoice voice in voices)
                _stylesByVoice[voice.ShortName] = voice.StyleList ?? [];

            return
            [
                .. voices.Select(v => new TtsVoiceInfo
                {
                    Id = v.ShortName,
                    Name = v.ShortName,
                    DisplayName = v.DisplayName,
                    Locale = v.Locale,
                    Gender = v.Gender,
                    Provider = ProviderName,
                    // Azure's list carries per-voice expressive styles (e.g. cheerful, angry); the locale/gender
                    // are the only other catalogue-relevant fields it exposes (no accent/age/preview url).
                    Styles = v.StyleList is { Count: > 0 } ? v.StyleList : null,
                }),
            ];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Azure TTS: Failed to fetch voice list");
            return [];
        }
    }

    /// <summary>
    /// Builds the SSML document sent to Azure. Both <paramref name="text"/> and <paramref name="voiceId"/> are
    /// caller-supplied and must be XML-escaped before interpolation — an unescaped <paramref name="voiceId"/>
    /// (e.g. containing <c>'&gt;&lt;speak&gt;</c>) would otherwise break out of the attribute and let a caller
    /// inject arbitrary SSML/prosody markup into the outbound synthesis request. <paramref name="ratePercent"/>/
    /// <paramref name="pitchPercent"/> are optional per-call prosody overrides, same clamping and <c>+0%</c>
    /// default as <see cref="EdgeTtsProvider.BuildSsml"/>.
    /// </summary>
    internal static string BuildSsml(
        string text,
        string voiceId,
        double? ratePercent = null,
        double? pitchPercent = null
    ) =>
        $"""
            <speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>
              <voice name='{SecurityElement.Escape(voiceId)}'>
                <prosody rate='{TtsProsody.FormatPercent(
                ratePercent
            )}' pitch='{TtsProsody.FormatPercent(
                pitchPercent
            )}'>{SecurityElement.Escape(text)}</prosody>
              </voice>
            </speak>
            """;

    /// <summary>
    /// One <c>&lt;speak&gt;</c>. Blocks of one voice that follow each other share one <c>&lt;voice&gt;</c>, so
    /// they flow as one sentence; each block is its own <c>&lt;prosody&gt;</c>. A pause sits inside the voice
    /// that speaks before it: Azure refuses a <c>&lt;break&gt;</c> between two voices (BadRequest, seen
    /// 2026-11-11).
    /// </summary>
    internal static string BuildSsml(
        IReadOnlyList<TtsSegment> segments,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? stylesByVoice = null
    )
    {
        StringBuilder ssml = new(
            "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xmlns:mstts='https://www.w3.org/2001/mstts' xml:lang='en-US'>"
        );
        for (int i = 0; i < segments.Count; i++)
        {
            TtsSegment block = segments[i];
            bool last = i == segments.Count - 1;
            bool flowsOn = i > 0 && segments[i - 1].VoiceId == block.VoiceId;
            if (!flowsOn)
                ssml.Append("<voice name='")
                    .Append(SecurityElement.Escape(block.VoiceId))
                    .Append("'>");

            bool styled =
                block.Style is not null
                && TtsSpeechOptions.Styles.Contains(block.Style)
                && stylesByVoice?.TryGetValue(block.VoiceId, out IReadOnlyList<string>? styles)
                    == true
                && styles.Contains(block.Style, StringComparer.OrdinalIgnoreCase);
            if (styled)
                ssml.Append("<mstts:express-as style='")
                    .Append(SecurityElement.Escape(block.Style))
                    .Append("'>");
            AppendBlock(ssml, block, flowsOn);
            if (styled)
                ssml.Append("</mstts:express-as>");

            if (!last && block.BreakAfterMs > 0)
                ssml.Append("<break time='")
                    .Append(Math.Min(block.BreakAfterMs, TtsProsody.MaxBreakMs))
                    .Append("ms'/>");

            if (last || segments[i + 1].VoiceId != block.VoiceId)
                ssml.Append("</voice>");
        }

        return ssml.Append("</speak>").ToString();
    }

    // How Azure speaks a stressed block: slower, higher and louder than the block asked for. The emphasis
    // element is no use here: Azure honors it for three voices only (docs read 2026-11-11).
    private const double StressRate = -15;
    private const double StressPitch = 12;
    private const double StressVolume = 30;

    /// <summary>
    /// One block: a prosody with its rate, pitch and volume, moved by the stress steps when stressed. A block
    /// that flows on from the one before it starts with a space INSIDE its prosody: an XML reader may drop a
    /// space that stands alone between two elements, and the words would run together.
    /// </summary>
    private static void AppendBlock(StringBuilder ssml, TtsSegment block, bool flowsOn)
    {
        double? volume = block.Stressed switch
        {
            true => (block.VolumePercent ?? 0) + StressVolume,
            false => block.VolumePercent,
        };
        ssml.Append("<prosody rate='")
            .Append(
                TtsProsody.FormatPercent(
                    block.Stressed ? (block.RatePercent ?? 0) + StressRate : block.RatePercent
                )
            )
            .Append("' pitch='")
            .Append(
                TtsProsody.FormatPercent(
                    block.Stressed ? (block.PitchPercent ?? 0) + StressPitch : block.PitchPercent
                )
            )
            .Append('\'');
        if (volume is not null)
            ssml.Append(" volume='").Append(TtsProsody.FormatPercent(volume)).Append('\'');
        ssml.Append('>')
            .Append(flowsOn ? " " : string.Empty)
            .Append(
                (block.SayAs is null || !TtsSpeechOptions.SayAsValues.Contains(block.SayAs)) switch
                {
                    true => WithPhonemes(block),
                    false =>
                        $"<say-as interpret-as='{SayAsValue(block.SayAs)}'>{SecurityElement.Escape(block.Text)}</say-as>",
                }
            )
            .Append("</prosody>");
    }

    private static string SayAsValue(string sayAs) => sayAs == "digits" ? "number_digit" : sayAs;

    /// <summary>
    /// The block's words, escaped, with every word that has an exact sound inside a <c>&lt;phoneme&gt;</c>. The
    /// plain word stays inside the element: that is the fallback Azure's docs ask for. One pass over the text,
    /// longest word first, whole words only, so a sound never lands inside another word or inside a tag.
    /// </summary>
    private static string WithPhonemes(TtsSegment block)
    {
        string text = SecurityElement.Escape(block.Text);
        if (block.Phonemes is not { Count: > 0 })
            return text;

        Dictionary<string, string> sounds = new(StringComparer.OrdinalIgnoreCase);
        foreach (TtsPhoneme phoneme in block.Phonemes)
            sounds.TryAdd(SecurityElement.Escape(phoneme.Spoken), phoneme.Ipa);
        string words = string.Join(
            '|',
            sounds.Keys.OrderByDescending(word => word.Length).Select(Regex.Escape)
        );
        try
        {
            return Regex.Replace(
                text,
                $@"(?<!\w)(?:{words})(?!\w)",
                match =>
                    $"<phoneme alphabet='ipa' ph='{SecurityElement.Escape(sounds[match.Value])}'>{match.Value}</phoneme>",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                PhonemeMatchTimeout
            );
        }
        catch (RegexMatchTimeoutException)
        {
            return text;
        }
    }

    private static readonly TimeSpan PhonemeMatchTimeout = TimeSpan.FromMilliseconds(250);

    private static TtsSynthesisResult EmptyResult(string voiceId) =>
        new()
        {
            AudioData = [],
            DurationMs = 0,
            Provider = ProviderName,
            VoiceId = voiceId,
            ContentHash = string.Empty,
        };

    private sealed class AzureVoice
    {
        public string ShortName { get; set; } = null!;
        public string DisplayName { get; set; } = null!;
        public string Locale { get; set; } = null!;
        public string Gender { get; set; } = null!;
        public List<string>? StyleList { get; set; }
    }
}
