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
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Common.Models.Crypto;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Interfaces;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Per-channel TTS settings over the <see cref="TtsConfig"/> table (tts.md P.1) — one row per channel,
/// created on first write; a channel with no row reads as the binding new-channel defaults. Also owns the
/// voice catalog read and the per-viewer voice assignments. BYOK cipher columns are written by the key
/// vault flow, never through this surface.
/// </summary>
public class TtsConfigService : ITtsConfigService
{
    /// <summary>Bound into every BYOK cipher's AAD; bump only alongside a re-encryption pass.</summary>
    private const int ByokKeyVersion = 1;

    private readonly IApplicationDbContext _db;
    private readonly ITtsService _ttsService;
    private readonly IEventBus _eventBus;
    private readonly ISubjectKeyService _subjectKeys;
    private readonly IUserService _users;
    private readonly IPlatformTtsVoiceDefault _platformVoice;
    private readonly ITtsLexiconService _lexicon;
    private readonly ISpokenNameFormatter _spokenNames;
    private readonly ITtsVoiceSampleStore? _samples;
    private readonly TimeProvider _clock;

    public TtsConfigService(
        IApplicationDbContext db,
        ITtsService ttsService,
        IEventBus eventBus,
        ISubjectKeyService subjectKeys,
        IUserService users,
        IPlatformTtsVoiceDefault platformVoice,
        ITtsLexiconService lexicon,
        ISpokenNameFormatter spokenNames,
        ITtsVoiceSampleStore? samples = null,
        TimeProvider? clock = null
    )
    {
        _samples = samples;
        _clock = clock ?? TimeProvider.System;
        _db = db;
        _ttsService = ttsService;
        _eventBus = eventBus;
        _subjectKeys = subjectKeys;
        _users = users;
        _platformVoice = platformVoice;
        _lexicon = lexicon;
        _spokenNames = spokenNames;
    }

    public async Task<Result<TtsConfigDto>> GetConfigAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        // No row yet = the binding new-channel defaults; the row is created on first write, not on read.
        return Result.Success(await ToDtoAsync(config ?? new TtsConfig(), cancellationToken));
    }

    /// <summary>Upper bound of the bits gate; mirrors the <c>[Range]</c> on <see cref="UpdateTtsConfigDto.MinBitsToTts"/>.</summary>
    private const int MinBitsToTtsMax = 1_000_000;

    private static Result<TtsConfigDto> Refuse(string message, string key, string field) =>
        Result.Failure<TtsConfigDto>(
            message,
            "VALIDATION_FAILED",
            errorData: new TtsConfigViolation(key, field)
        );

    private static Result<TtsConfigDto> RefuseRegion(string field) =>
        Refuse(TtsConfigOptions.AzureRegionRule, TtsConfigViolation.AzureRegionInvalid, field);

    public async Task<Result<TtsConfigDto>> UpdateConfigAsync(
        Guid broadcasterId,
        UpdateTtsConfigDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (request.MaxCharacters is < 1 or > TtsConfigOptions.MaxCharactersLimit)
            return Refuse(
                $"{nameof(UpdateTtsConfigDto.MaxCharacters)} must be between 1 and {TtsConfigOptions.MaxCharactersLimit}.",
                TtsConfigViolation.MaxCharactersOutOfRange,
                "maxCharacters"
            );
        if (request.CooldownSeconds is < 0 or > TtsConfigOptions.CooldownSecondsMax)
            return Refuse(
                $"{nameof(UpdateTtsConfigDto.CooldownSeconds)} must be between 0 and {TtsConfigOptions.CooldownSecondsMax}.",
                TtsConfigViolation.CooldownOutOfRange,
                "cooldownSeconds"
            );
        if (request.MinBitsToTts is < 0 or > MinBitsToTtsMax)
            return Refuse(
                $"{nameof(UpdateTtsConfigDto.MinBitsToTts)} must be between 0 and {MinBitsToTtsMax}.",
                TtsConfigViolation.MinBitsOutOfRange,
                "minBitsToTts"
            );
        // Blank clears the region; anything else has to be a region name.
        string? region = request.AzureRegion?.Trim();
        if (region is { Length: > 0 } && TtsConfigOptions.AzureRegionName(region) is null)
            return RefuseRegion("azureRegion");

        Result budgetCheck = TtsBudgetPlan.Validate(
            request.ProviderBudgets,
            request.FallbackProviders
        );
        if (budgetCheck.IsFailure)
            return Result.Failure<TtsConfigDto>(budgetCheck.ErrorMessage!, budgetCheck.ErrorCode!);

        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        if (config is null)
        {
            config = new() { BroadcasterId = broadcasterId };
            _db.TtsConfigs.Add(config);
        }

        if (request.IsEnabled.HasValue)
            config.IsEnabled = request.IsEnabled.Value;
        if (request.Mode is not null)
            config.Mode = request.Mode;
        if (request.DefaultProvider is not null)
            config.DefaultProvider = request.DefaultProvider;
        if (request.ProviderBudgets is not null)
            config.ProviderBudgetsJson = System.Text.Json.JsonSerializer.Serialize(
                request.ProviderBudgets
            );
        if (request.FallbackProviders is not null)
            config.FallbackProvidersJson = System.Text.Json.JsonSerializer.Serialize(
                request.FallbackProviders
            );
        // A channel's own pick takes it off the platform default; the explicit follow flag puts it back.
        if (request.FollowPlatformDefaultVoice == true)
            config.DefaultVoiceId = null;
        else if (request.DefaultVoiceId is not null)
            config.DefaultVoiceId = request.DefaultVoiceId;
        if (request.MaxCharacters.HasValue)
            config.MaxCharacters = request.MaxCharacters.Value;
        if (request.MinPermission is not null)
            config.MinPermission = request.MinPermission;
        if (request.CooldownSeconds.HasValue)
            config.CooldownSeconds = request.CooldownSeconds.Value;
        if (request.SkipBotMessages.HasValue)
            config.SkipBotMessages = request.SkipBotMessages.Value;
        if (request.ReadUsernames.HasValue)
            config.ReadUsernames = request.ReadUsernames.Value;
        if (request.ProfanityCensorEnabled.HasValue)
            config.ProfanityCensorEnabled = request.ProfanityCensorEnabled.Value;
        if (request.ModApprovalRequired.HasValue)
            config.ModApprovalRequired = request.ModApprovalRequired.Value;
        if (request.MinBitsToTts.HasValue)
            config.MinBitsToTts = request.MinBitsToTts.Value == 0 ? null : request.MinBitsToTts;
        if (request.ViewerVoiceSelfServiceEnabled.HasValue)
            config.ViewerVoiceSelfServiceEnabled = request.ViewerVoiceSelfServiceEnabled.Value;
        if (region is not null)
            config.AzureRegion = TtsConfigOptions.AzureRegionName(region);

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterId, cancellationToken);

        return Result.Success(await ToDtoAsync(config, cancellationToken));
    }

    public async Task<Result<TtsConfigDto>> GetDefaultConfigAsync(
        CancellationToken cancellationToken = default
    ) => Result.Success(await ToDtoAsync(new TtsConfig(), cancellationToken));

    public async Task<Result<TtsConfigDto>> ResetConfigAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        // No row = the channel already reads as the defaults; a reset never creates one.
        if (config is null)
            return await GetDefaultConfigAsync(cancellationToken);

        // The entity's own initializers ARE the defaults, so a reset can never drift from a fresh channel.
        // Deliberately untouched: the default voice (its own reset is FollowPlatformDefaultVoice), the BYOK
        // cipher envelope + region, the provider budgets + fallback order (their own panel), and the lexicon /
        // per-viewer voices (other tables).
        TtsConfig defaults = new();
        config.IsEnabled = defaults.IsEnabled;
        config.Mode = defaults.Mode;
        config.DefaultProvider = defaults.DefaultProvider;
        config.MaxCharacters = defaults.MaxCharacters;
        config.MinPermission = defaults.MinPermission;
        config.CooldownSeconds = defaults.CooldownSeconds;
        config.SkipBotMessages = defaults.SkipBotMessages;
        config.ReadUsernames = defaults.ReadUsernames;
        config.ProfanityCensorEnabled = defaults.ProfanityCensorEnabled;
        config.ModApprovalRequired = defaults.ModApprovalRequired;
        config.MinBitsToTts = defaults.MinBitsToTts;
        config.ViewerVoiceSelfServiceEnabled = defaults.ViewerVoiceSelfServiceEnabled;

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterId, cancellationToken);

        return Result.Success(await ToDtoAsync(config, cancellationToken));
    }

    public async Task<Result<TtsConfigDto>> SetByokKeyAsync(
        Guid broadcasterId,
        string provider,
        SetTtsByokKeyDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (provider is not ("azure" or "elevenlabs"))
            return Errors
                .ValidationFailed($"Unknown BYOK TTS provider '{provider}'.")
                .ToTyped<TtsConfigDto>();
        if (string.IsNullOrWhiteSpace(request.ApiKey))
            return Errors.ValidationFailed("An API key is required.").ToTyped<TtsConfigDto>();
        // Only Azure has a region: absent keeps the stored one, blank clears it, as the config save does.
        string? region = request.Region?.Trim();
        if (
            provider == "azure"
            && region is { Length: > 0 }
            && TtsConfigOptions.AzureRegionName(region) is null
        )
            return RefuseRegion("region");

        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        if (config is null)
        {
            config = new() { BroadcasterId = broadcasterId };
            _db.TtsConfigs.Add(config);
        }

        // One DEK per channel wraps both provider keys; destroying it crypto-shreds them (gdpr-crypto §3.4).
        if (config.SubjectKeyId is null)
        {
            Result<Guid> keyId = await ResolveSubjectKeyAsync(broadcasterId, cancellationToken);
            if (keyId.IsFailure)
                return Result.Failure<TtsConfigDto>(keyId.ErrorMessage!, keyId.ErrorCode!);
            config.SubjectKeyId = keyId.Value;
        }

        Result<CipherPayload> sealedKey = await _subjectKeys.ProtectAsync(
            config.SubjectKeyId.Value,
            request.ApiKey,
            new(
                TenantId: broadcasterId.ToString(),
                Provider: provider,
                TokenType: "api_key",
                KeyVersion: ByokKeyVersion.ToString()
            ),
            resourceTable: "TtsConfigs",
            resourceColumn: provider == "azure" ? "AzureApiKeyCipher" : "ElevenLabsApiKeyCipher",
            cancellationToken
        );
        if (sealedKey.IsFailure)
            return Result.Failure<TtsConfigDto>(sealedKey.ErrorMessage!, sealedKey.ErrorCode!);

        if (provider == "azure")
        {
            config.AzureApiKeyCipher = sealedKey.Value.CipherText;
            config.AzureApiKeyNonce = sealedKey.Value.Nonce;
            config.AzureKeyVersion = ByokKeyVersion;
            if (region is not null)
                config.AzureRegion = TtsConfigOptions.AzureRegionName(region);
        }
        else
        {
            config.ElevenLabsApiKeyCipher = sealedKey.Value.CipherText;
            config.ElevenLabsApiKeyNonce = sealedKey.Value.Nonce;
            config.ElevenLabsKeyVersion = ByokKeyVersion;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterId, cancellationToken);
        return Result.Success(await ToDtoAsync(config, cancellationToken));
    }

    public async Task<Result<TtsConfigDto>> ClearByokKeyAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        if (provider is not ("azure" or "elevenlabs"))
            return Errors
                .ValidationFailed($"Unknown BYOK TTS provider '{provider}'.")
                .ToTyped<TtsConfigDto>();

        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        if (config is null)
            return Errors.NotFound<TtsConfigDto>("BYOK TTS key", provider);

        if (provider == "azure")
        {
            config.AzureApiKeyCipher = null;
            config.AzureApiKeyNonce = null;
            config.AzureKeyVersion = null;
            config.AzureRegion = null;
        }
        else
        {
            config.ElevenLabsApiKeyCipher = null;
            config.ElevenLabsApiKeyNonce = null;
            config.ElevenLabsKeyVersion = null;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(broadcasterId, cancellationToken);
        return Result.Success(await ToDtoAsync(config, cancellationToken));
    }

    /// <summary>The channel's TTS DEK identity, derived the same deterministic way the token vault does it.</summary>
    private async Task<Result<Guid>> ResolveSubjectKeyAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"tts:{broadcasterId}")
        );
        Guid subjectUserId = new(hash.AsSpan(0, 16));
        string subjectIdHash = Convert.ToHexStringLower(hash);
        return await _subjectKeys.GetOrCreateSubjectKeyAsync(
            subjectUserId,
            subjectIdHash,
            cancellationToken
        );
    }

    private async Task PublishConfigChangedAsync(Guid broadcasterId, CancellationToken ct) =>
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "tts-config",
                Action = "updated",
            },
            ct
        );

    public async Task<Result<PagedList<TtsVoiceDto>>> SearchOwnVoicesAsync(
        Guid broadcasterId,
        TtsVoiceQuery query,
        CancellationToken cancellationToken = default
    )
    {
        Result gate = await CheckSelfServiceEnabledAsync(broadcasterId, cancellationToken);
        if (gate.IsFailure)
            return Result.Failure<PagedList<TtsVoiceDto>>(gate.ErrorMessage!, gate.ErrorCode!);

        return await SearchVoicesAsync(query, cancellationToken);
    }

    public async Task<Result<PagedList<TtsVoiceDto>>> SearchVoicesAsync(
        TtsVoiceQuery query,
        CancellationToken cancellationToken = default
    )
    {
        int page = query.Page < 1 ? 1 : query.Page;
        int pageSize = Math.Clamp(query.PageSize, 1, 200);

        // Pre-sync: the catalogue table is empty → fall back to what the providers can enumerate live, filtered
        // and paged in memory (the catalogue sync fills the table so this branch stops firing).
        if (!await _db.TtsVoices.AnyAsync(cancellationToken))
            return Result.Success(
                await SearchProviderFallbackAsync(query, page, pageSize, cancellationToken)
            );

        IQueryable<TtsVoice> voices = _db.TtsVoices;

        if (!string.IsNullOrWhiteSpace(query.Locale))
        {
            string locale = query.Locale.Trim().ToLower();
            voices = voices.Where(v => v.Locale.ToLower() == locale);
        }
        if (!string.IsNullOrWhiteSpace(query.Gender))
        {
            string gender = query.Gender.Trim().ToLower();
            voices = voices.Where(v => v.Gender.ToLower() == gender);
        }
        if (!string.IsNullOrWhiteSpace(query.Provider))
        {
            string provider = query.Provider.Trim().ToLower();
            voices = voices.Where(v => v.Provider.ToLower() == provider);
        }
        if (!string.IsNullOrWhiteSpace(query.Accent))
        {
            string accent = query.Accent.Trim().ToLower();
            voices = voices.Where(v => v.Accent != null && v.Accent.ToLower() == accent);
        }
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            string q = query.Q.Trim().ToLower();
            // tts.md §6.2: lookup matches Id and Locale case-insensitively first (a full or partial voice id
            // like "en-US-AriaNeural" / "aria" must resolve), then falls through to the fuzzy name/tag fields —
            // a viewer typing "!voice british" or "!voice male" still lands the voice they mean.
            voices = voices.Where(v =>
                v.Id.ToLower().Contains(q)
                || v.Locale.ToLower().Contains(q)
                || v.Name.ToLower().Contains(q)
                || v.DisplayName.ToLower().Contains(q)
                || v.Gender.ToLower().Contains(q)
                || (v.Accent != null && v.Accent.ToLower().Contains(q))
                || (v.Description != null && v.Description.ToLower().Contains(q))
                || (v.TagsJson != null && v.TagsJson.ToLower().Contains(q))
            );
        }

        int total = await voices.CountAsync(cancellationToken);
        List<TtsVoice> pageRows = await voices
            .OrderBy(v => v.Provider)
            .ThenBy(v => v.Locale)
            .ThenBy(v => v.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        IReadOnlyList<TtsVoiceDto> dtos = [.. pageRows.Select(ToDto)];
        return Result.Success(new PagedList<TtsVoiceDto>(dtos, page, pageSize, total));
    }

    // Live-provider fallback used only while the catalogue table is empty (pre-sync). Enumerates, maps, filters
    // and pages entirely in memory — the provider lists are small and this path disappears once the sync runs.
    private async Task<PagedList<TtsVoiceDto>> SearchProviderFallbackAsync(
        TtsVoiceQuery query,
        int page,
        int pageSize,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<TtsVoiceInfo> providerVoices = await _ttsService.GetAvailableVoicesAsync(
            cancellationToken
        );
        List<TtsVoiceDto> ordered =
        [
            .. ApplyInMemoryFilter(providerVoices.Select(ToDto), query)
                .OrderBy(v => v.Provider)
                .ThenBy(v => v.Locale)
                .ThenBy(v => v.Name),
        ];
        IReadOnlyList<TtsVoiceDto> pageItems =
        [
            .. ordered.Skip((page - 1) * pageSize).Take(pageSize),
        ];
        return new(pageItems, page, pageSize, ordered.Count);
    }

    private static IEnumerable<TtsVoiceDto> ApplyInMemoryFilter(
        IEnumerable<TtsVoiceDto> voices,
        TtsVoiceQuery query
    )
    {
        if (!string.IsNullOrWhiteSpace(query.Locale))
            voices = voices.Where(v =>
                string.Equals(v.Locale, query.Locale, StringComparison.OrdinalIgnoreCase)
            );
        if (!string.IsNullOrWhiteSpace(query.Gender))
            voices = voices.Where(v =>
                string.Equals(v.Gender, query.Gender, StringComparison.OrdinalIgnoreCase)
            );
        if (!string.IsNullOrWhiteSpace(query.Provider))
            voices = voices.Where(v =>
                string.Equals(v.Provider, query.Provider, StringComparison.OrdinalIgnoreCase)
            );
        if (!string.IsNullOrWhiteSpace(query.Accent))
            voices = voices.Where(v =>
                string.Equals(v.Accent, query.Accent, StringComparison.OrdinalIgnoreCase)
            );
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            string q = query.Q.Trim();
            voices = voices.Where(v =>
                v.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.Locale.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || v.Gender.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (v.Accent?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || (v.Description?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || v.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))
            );
        }
        return voices;
    }

    private static TtsVoiceDto ToDto(TtsVoice v) =>
        new(
            v.Id,
            v.Name,
            v.DisplayName,
            v.Locale,
            v.Gender,
            v.Provider,
            v.IsDefault,
            v.Accent,
            v.Age,
            ParseList(v.StylesJson),
            ParseList(v.TagsJson),
            v.Description,
            v.PreviewUrl
        );

    private static TtsVoiceDto ToDto(TtsVoiceInfo v) =>
        new(
            v.Id,
            v.Name,
            v.DisplayName,
            v.Locale,
            v.Gender,
            v.Provider,
            IsDefault: false,
            v.Accent,
            v.Age,
            v.Styles?.ToList() ?? [],
            v.Tags?.ToList() ?? [],
            v.Description,
            v.PreviewUrl
        );

    // Parses a stored JSON array column (StylesJson / TagsJson) into a list; null/blank/malformed → empty.
    private static IReadOnlyList<string> ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonConvert.DeserializeObject<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // True when the catalogue contains the voice, or (pre-sync, empty catalogue) a provider can enumerate it.
    // tts.md §6.2: VoiceId validation matches Id case-insensitively — "en-US-AriaNeural" and "en-us-arianeural"
    // are the same voice.
    private async Task<bool> VoiceExistsAsync(string voiceId, CancellationToken cancellationToken)
    {
        string idLower = voiceId.ToLower();
        if (await _db.TtsVoices.AnyAsync(v => v.Id.ToLower() == idLower, cancellationToken))
            return true;
        if (await _db.TtsVoices.AnyAsync(cancellationToken))
            return false; // catalogue present but no match
        IReadOnlyList<TtsVoiceInfo> providerVoices = await _ttsService.GetAvailableVoicesAsync(
            cancellationToken
        );
        return providerVoices.Any(v =>
            string.Equals(v.Id, voiceId, StringComparison.OrdinalIgnoreCase)
        );
    }

    public async Task<Result<TtsTestResultDto>> TestVoiceAsync(
        Guid broadcasterId,
        TtsTestRequestDto request,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // The voice's own introduction is the same for every channel: it plays from storage once it was made,
            // and it skips this channel's pronunciation rules so the stored clip suits every channel.
            bool isIntroduction = string.IsNullOrWhiteSpace(request.Text);
            if (isIntroduction && _samples is not null)
            {
                TtsResult? stored = await _samples.GetAsync(request.VoiceId, cancellationToken);
                if (stored is not null)
                    return Result.Success(ToTestResult(stored));
            }

            string text = isIntroduction switch
            {
                true => await ComposeSampleAsync(request.VoiceId, cancellationToken),
                false => request.Text!,
            };
            TtsPronouncedText pronounced = isIntroduction switch
            {
                true => new(text, []),
                false => await _lexicon.PronounceAsync(broadcasterId, text, cancellationToken),
            };
            if (
                !isIntroduction
                && (TtsSpeechSafety.Holds(text) || TtsSpeechSafety.Holds(pronounced.Text))
            )
                return Result.Failure<TtsTestResultDto>(
                    TtsSpeechSafety.RefusalMessage,
                    "VALIDATION_FAILED"
                );
            string spoken = _spokenNames.ApplyToText(pronounced.Text, []);
            // A text with exact sounds travels as one block, so the sample sounds like the live line.
            TtsResult result = (pronounced.Phonemes.Count == 0) switch
            {
                true => await _ttsService.SynthesizeAsync(
                    spoken,
                    request.VoiceId,
                    ct: cancellationToken
                ),
                false => await _ttsService.SynthesizeSegmentsAsync(
                    [new(spoken, request.VoiceId, Phonemes: pronounced.Phonemes)],
                    cancellationToken
                ),
            };
            if (isIntroduction && _samples is not null)
                await _samples.SaveAsync(request.VoiceId, result, cancellationToken);

            return Result.Success(ToTestResult(result));
        }
        catch (Exception)
        {
            return Errors.ExternalServiceUnavailable("TTS").ToTyped<TtsTestResultDto>();
        }
    }

    private static TtsTestResultDto ToTestResult(TtsResult result) =>
        new(
            result.VoiceId,
            result.Provider,
            result.DurationMs,
            Convert.ToBase64String(result.AudioData)
        );

    // The voice introduces itself by name; a voice missing from the catalogue speaks its id in English.
    private async Task<string> ComposeSampleAsync(
        string voiceId,
        CancellationToken cancellationToken
    )
    {
        string idLower = voiceId.ToLower();
        TtsVoice? voice = await _db.TtsVoices.FirstOrDefaultAsync(
            v => v.Id.ToLower() == idLower,
            cancellationToken
        );
        return (voice is null) switch
        {
            true => TtsVoiceSampleComposer.Compose(voiceId, string.Empty, false),
            false => TtsVoiceSampleComposer.Compose(
                voice.Name,
                voice.Locale,
                TtsVoiceSampleComposer.IsMultilingual(voice.Name, voice.Provider)
            ),
        };
    }

    public async Task<Result<UserTtsVoiceDto>> GetUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        UserTtsVoice? assignment = await _db.UserTtsVoices.FirstOrDefaultAsync(
            v => v.BroadcasterId == broadcasterId && v.Provider == platform && v.UserId == userId,
            cancellationToken
        );

        if (assignment is null)
            return Errors.NotFound<UserTtsVoiceDto>("TTS voice assignment", userId);

        return Result.Success(new UserTtsVoiceDto(assignment.UserId, assignment.VoiceId));
    }

    public async Task<Result<UserTtsVoiceDto>> SetUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        SetUserVoiceDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(userId))
            return Errors.ValidationFailed("A viewer id is required.").ToTyped<UserTtsVoiceDto>();

        // Truthful: only accept a voice the channel can actually synthesize — the same set the picker shows and
        // the dispatch resolver hands to the provider. A voice that could never play is rejected, not stored.
        if (!await VoiceExistsAsync(request.VoiceId, cancellationToken))
            return Errors.NotFound<UserTtsVoiceDto>("TTS voice", request.VoiceId);

        UserTtsVoice? existing = await _db.UserTtsVoices.FirstOrDefaultAsync(
            v => v.BroadcasterId == broadcasterId && v.Provider == platform && v.UserId == userId,
            cancellationToken
        );

        if (existing is not null)
        {
            existing.VoiceId = request.VoiceId;
        }
        else
        {
            _db.UserTtsVoices.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Provider = platform,
                    UserId = userId,
                    VoiceId = request.VoiceId,
                }
            );
        }

        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success(new UserTtsVoiceDto(userId, request.VoiceId));
    }

    private const int MaxImportRows = 500;

    public async Task<Result<TtsVoiceImportResultDto>> ImportUserVoiceAssignmentsAsync(
        Guid broadcasterId,
        IReadOnlyList<TtsVoiceAssignmentRowDto> rows,
        bool createMissing = false,
        CancellationToken cancellationToken = default
    )
    {
        if (rows.Count > MaxImportRows)
            return Errors
                .ValidationFailed(
                    $"A voice-assignment import is capped at {MaxImportRows} rows per request."
                )
                .ToTyped<TtsVoiceImportResultDto>();
        if (rows.Count == 0)
            return Result.Success(new TtsVoiceImportResultDto(0, []));

        // One query per lookup table, not per row: known Twitch users (only created per-row when the caller
        // opted into createMissing), the voice ids the channel can actually synthesize, and the viewer
        // assignments that already exist.
        List<string> userIds = [.. rows.Select(r => r.TwitchUserId).Distinct()];
        HashSet<string> knownUsers = (
            await _db
                .UserIdentities.Where(i =>
                    i.Provider == Domain.Identity.Enums.AuthEnums.Platform.Twitch
                    && userIds.Contains(i.ProviderUserId)
                )
                .Select(i => i.ProviderUserId)
                .ToListAsync(cancellationToken)
        ).ToHashSet(StringComparer.Ordinal);

        // tts.md §6.2: VoiceId matches case-insensitively everywhere else (VoiceExistsAsync,
        // SearchVoicesAsync) — the bulk import must resolve the same way, or a row whose casing
        // differs from the catalogue silently drops (or, worse, would land under the caller's raw
        // casing instead of the real catalogue voice). Key the lookup by lowercase Id but keep the
        // catalogue's REAL casing as the value, so an assignment always persists the exact id the
        // dispatch resolver and every other lookup on this surface will match.
        List<string> voiceIds = [.. rows.Select(r => r.VoiceId).Distinct()];
        List<string> voiceIdsLower = [.. voiceIds.Select(id => id.ToLower())];
        Dictionary<string, string> knownVoicesByLowerId = (
            await _db
                .TtsVoices.Where(v => voiceIdsLower.Contains(v.Id.ToLower()))
                .Select(v => v.Id)
                .ToListAsync(cancellationToken)
        )
            .GroupBy(id => id.ToLower())
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        // Pre-sync fallback: an empty catalogue means "what the providers enumerate" is the valid set.
        if (knownVoicesByLowerId.Count == 0 && !await _db.TtsVoices.AnyAsync(cancellationToken))
        {
            IReadOnlyList<TtsVoiceInfo> providerVoices = await _ttsService.GetAvailableVoicesAsync(
                cancellationToken
            );
            knownVoicesByLowerId = providerVoices
                .Select(v => v.Id)
                .Where(id => voiceIdsLower.Contains(id.ToLower()))
                .GroupBy(id => id.ToLower())
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }

        Dictionary<string, UserTtsVoice> existing = await _db
            .UserTtsVoices.Where(v =>
                v.BroadcasterId == broadcasterId
                && v.Provider == Domain.Identity.Enums.AuthEnums.Platform.Twitch
                && userIds.Contains(v.UserId)
            )
            .ToDictionaryAsync(v => v.UserId, cancellationToken);

        int imported = 0;
        List<TtsVoiceImportSkipDto> skipped = [];
        foreach (TtsVoiceAssignmentRowDto row in rows)
        {
            // Voice first: a row whose voice can never play skips outright — createMissing must not mint a
            // viewer User for an assignment that would be dropped anyway. Resolve to the catalogue's real
            // Id — never the caller's raw casing — so the persisted assignment is truthfully the voice
            // that will be heard.
            if (
                !knownVoicesByLowerId.TryGetValue(
                    row.VoiceId.ToLower(),
                    out string? resolvedVoiceId
                )
            )
            {
                skipped.Add(new(row.TwitchUserId, "unknown_voice"));
                continue;
            }
            if (!knownUsers.Contains(row.TwitchUserId))
            {
                // Opt-in migration path: a legacy-bot viewer who has never chatted here yet gets a bare
                // viewer User row via the SAME get-or-create seam every chat-ingest handler uses (viewer
                // identity rule) — never a hand-rolled insert. Without a username there is nothing real
                // to create from, so the row still skips.
                if (!createMissing || string.IsNullOrWhiteSpace(row.Username))
                {
                    skipped.Add(new(row.TwitchUserId, "unknown_user"));
                    continue;
                }

                Result<Application.Identity.Dtos.UserDto> created = await _users.GetOrCreateAsync(
                    row.TwitchUserId,
                    row.Username,
                    row.Username,
                    Domain.Identity.Enums.AuthEnums.Platform.Twitch,
                    cancellationToken
                );
                if (created.IsFailure)
                {
                    skipped.Add(new(row.TwitchUserId, "unknown_user"));
                    continue;
                }
                knownUsers.Add(row.TwitchUserId);
            }

            if (existing.TryGetValue(row.TwitchUserId, out UserTtsVoice? assignment))
            {
                assignment.VoiceId = resolvedVoiceId;
            }
            else
            {
                UserTtsVoice created = new()
                {
                    BroadcasterId = broadcasterId,
                    Provider = Domain.Identity.Enums.AuthEnums.Platform.Twitch,
                    UserId = row.TwitchUserId,
                    VoiceId = resolvedVoiceId,
                };
                _db.UserTtsVoices.Add(created);
                existing[row.TwitchUserId] = created; // a later duplicate row upserts, not double-inserts
            }
            imported++;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success(new TtsVoiceImportResultDto(imported, skipped));
    }

    public async Task<Result> ClearUserVoiceAsync(
        Guid broadcasterId,
        string platform,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        UserTtsVoice? existing = await _db.UserTtsVoices.FirstOrDefaultAsync(
            v => v.BroadcasterId == broadcasterId && v.Provider == platform && v.UserId == userId,
            cancellationToken
        );

        if (existing is null)
            return Result.Failure($"TTS voice assignment '{userId}' was not found.", "NOT_FOUND");

        _db.UserTtsVoices.Remove(existing);
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<UserTtsVoiceDto>> SetOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        SetUserVoiceDto request,
        CancellationToken cancellationToken = default
    )
    {
        Result gate = await CheckSelfServiceEnabledAsync(broadcasterId, cancellationToken);
        if (gate.IsFailure)
            return Result.Failure<UserTtsVoiceDto>(gate.ErrorMessage!, gate.ErrorCode!);
        // The self-service gate passed; the upsert + catalogue validation is the same as the moderator path.
        return await SetUserVoiceAsync(
            broadcasterId,
            platform,
            viewerUserId,
            request,
            cancellationToken
        );
    }

    public async Task<Result<UserTtsVoiceDto?>> GetOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        CancellationToken cancellationToken = default
    )
    {
        // A read is never gated — showing "you use the channel default" is harmless even when self-service is off.
        UserTtsVoice? assignment = await _db.UserTtsVoices.FirstOrDefaultAsync(
            v =>
                v.BroadcasterId == broadcasterId
                && v.Provider == platform
                && v.UserId == viewerUserId,
            cancellationToken
        );
        return Result.Success(
            assignment is null ? null : new UserTtsVoiceDto(assignment.UserId, assignment.VoiceId)
        );
    }

    public async Task<Result> ClearOwnVoiceAsync(
        Guid broadcasterId,
        string platform,
        string viewerUserId,
        CancellationToken cancellationToken = default
    )
    {
        Result gate = await CheckSelfServiceEnabledAsync(broadcasterId, cancellationToken);
        if (gate.IsFailure)
            return gate;
        Result cleared = await ClearUserVoiceAsync(
            broadcasterId,
            platform,
            viewerUserId,
            cancellationToken
        );
        // Resetting a voice you never set is a no-op success, not an error, for a viewer-facing command.
        return cleared.IsSuccess || cleared.ErrorCode == "NOT_FOUND" ? Result.Success() : cleared;
    }

    // The self-service gate: TTS must be enabled AND viewer self-service allowed. A missing config row reads
    // as the binding new-channel defaults (both on), so a brand-new channel already lets viewers self-serve.
    private async Task<Result> CheckSelfServiceEnabledAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            cancellationToken
        );
        TtsConfig effective = config ?? new TtsConfig();
        if (!effective.IsEnabled)
            return Result.Failure("TTS is turned off on this channel.", "FEATURE_DISABLED");
        if (!effective.ViewerVoiceSelfServiceEnabled)
            return Result.Failure(
                "Picking your own voice is turned off on this channel.",
                "FEATURE_DISABLED"
            );
        return Result.Success();
    }

    // The read model reports the EFFECTIVE voice: a channel that never picked one follows the platform default
    // voice, resolved here on every read so an admin change shows (and speaks) without a redeploy.
    private async Task<TtsConfigDto> ToDtoAsync(TtsConfig c, CancellationToken cancellationToken)
    {
        IReadOnlyList<TtsProviderBudgetDto> budgets = TtsBudgetPlan.Parse(c.ProviderBudgetsJson);
        List<TtsProviderBudgetStatusDto> budgetStatuses = [];
        foreach (TtsProviderBudgetDto budget in budgets)
        {
            TtsBudgetUsage providerUsage = await TtsBudgetLedger.ReadAsync(
                _db,
                c.BroadcasterId,
                budget.Provider,
                "default",
                _clock.GetUtcNow().UtcDateTime,
                cancellationToken
            );
            List<TtsBudgetShareStatusDto> shares = [];
            foreach (TtsBudgetShareDto share in TtsBudgetPlan.EffectiveShares(budget))
            {
                TtsBudgetUsage usage = await TtsBudgetLedger.ReadAsync(
                    _db,
                    c.BroadcasterId,
                    budget.Provider,
                    share.Name,
                    _clock.GetUtcNow().UtcDateTime,
                    cancellationToken
                );
                shares.Add(
                    new(
                        share.Name,
                        share.MonthlyCharacters,
                        usage.ShareUsed,
                        Math.Max(0, share.MonthlyCharacters - usage.ShareUsed)
                    )
                );
            }
            budgetStatuses.Add(
                new(
                    budget.Provider,
                    budget.MonthlyCharacters,
                    providerUsage.ProviderUsed,
                    Math.Max(0, budget.MonthlyCharacters - providerUsage.ProviderUsed),
                    shares
                )
            );
        }
        bool follows = c.DefaultVoiceId is null;
        string? voiceId = follows switch
        {
            true => await _platformVoice.GetVoiceIdAsync(cancellationToken),
            false => c.DefaultVoiceId,
        };
        return new(
            c.IsEnabled,
            c.Mode,
            c.DefaultProvider,
            voiceId,
            c.MaxCharacters,
            c.MinPermission,
            c.SkipBotMessages,
            c.ReadUsernames,
            c.ProfanityCensorEnabled,
            c.ModApprovalRequired,
            c.MinBitsToTts,
            c.ViewerVoiceSelfServiceEnabled,
            HasAzureByokKey: c.AzureApiKeyCipher is not null,
            HasElevenLabsByokKey: c.ElevenLabsApiKeyCipher is not null,
            AzureRegion: c.AzureRegion,
            FollowsPlatformDefaultVoice: follows,
            CooldownSeconds: c.CooldownSeconds,
            ProviderBudgets: budgetStatuses,
            FallbackProviders: TtsBudgetPlan.ParseFallback(c.FallbackProvidersJson)
        );
    }
}
