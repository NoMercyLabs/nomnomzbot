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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Interfaces;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// tts.md §3.2 — builds the channel's effective provider. Edge needs no key and returns the shared
/// adapter; azure/elevenlabs open the channel's <see cref="TtsConfig"/> BYOK cipher envelope through the
/// vault (<see cref="ISubjectKeyService.UnprotectAsync"/> under the row's <c>SubjectKeyId</c>, AAD-bound to
/// tenant + provider + <c>api_key</c> + key version — gdpr-crypto §3.4) and bind a fresh adapter to the
/// decrypted key. No persistence, no events, no cipher primitives of its own.
/// </summary>
public sealed class ByokTtsProviderFactory : IByokTtsProviderFactory
{
    private readonly IApplicationDbContext _db;
    private readonly ISubjectKeyService _subjectKeys;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IEnumerable<ITtsProvider> _sharedProviders;

    public ByokTtsProviderFactory(
        IApplicationDbContext db,
        ISubjectKeyService subjectKeys,
        IHttpClientFactory httpClientFactory,
        ILoggerFactory loggerFactory,
        IEnumerable<ITtsProvider> sharedProviders
    )
    {
        _db = db;
        _subjectKeys = subjectKeys;
        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
        _sharedProviders = sharedProviders;
    }

    public async Task<Result<ITtsProvider>> CreateForChannelAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken ct = default
    )
    {
        if (provider == "edge")
        {
            ITtsProvider? edge = _sharedProviders.OfType<EdgeTtsProvider>().FirstOrDefault();
            return (edge is not null) switch
            {
                true => Result.Success(edge),
                false => Result.Failure<ITtsProvider>(
                    "The edge TTS provider is not registered.",
                    "SERVICE_UNAVAILABLE"
                ),
            };
        }

        if (provider is not ("azure" or "elevenlabs"))
            return Errors
                .ValidationFailed($"Unknown TTS provider '{provider}'.")
                .ToTyped<ITtsProvider>();

        TtsConfig? config = await _db.TtsConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );

        (string? cipher, string? nonce, int? keyVersion) = provider switch
        {
            "azure" => (
                config?.AzureApiKeyCipher,
                config?.AzureApiKeyNonce,
                config?.AzureKeyVersion
            ),
            _ => (
                config?.ElevenLabsApiKeyCipher,
                config?.ElevenLabsApiKeyNonce,
                config?.ElevenLabsKeyVersion
            ),
        };

        if (
            config?.SubjectKeyId is not { } keyId
            || cipher is null
            || nonce is null
            || keyVersion is null
        )
            return Errors.NotFound<ITtsProvider>("BYOK TTS key", provider);

        // A stored region that is no region name is an unfinished setup: nothing is opened or dialed.
        // A blank one is the bot's default, as the settings page says under the box.
        string? azureRegion = TtsConfigOptions.AzureRegionName(
            string.IsNullOrWhiteSpace(config.AzureRegion) ? "westeurope" : config.AzureRegion
        );
        if (provider == "azure" && azureRegion is null)
            return Errors.NotFound<ITtsProvider>("BYOK TTS key", provider);

        Result<string> apiKey = await _subjectKeys.UnprotectAsync(
            keyId,
            new(CipherText: cipher, Nonce: nonce),
            new(
                TenantId: broadcasterId.ToString(),
                Provider: provider,
                TokenType: "api_key",
                KeyVersion: keyVersion.Value.ToString()
            ),
            ct
        );
        if (apiKey.IsFailure)
            return Result.Failure<ITtsProvider>(apiKey.ErrorMessage!, apiKey.ErrorCode!);

        return provider switch
        {
            "azure" => Result.Success<ITtsProvider>(
                new AzureTtsProvider(
                    _httpClientFactory,
                    _loggerFactory.CreateLogger<AzureTtsProvider>(),
                    apiKey.Value,
                    azureRegion
                )
            ),
            _ => Result.Success<ITtsProvider>(
                new ElevenLabsTtsProvider(
                    _httpClientFactory,
                    _loggerFactory.CreateLogger<ElevenLabsTtsProvider>(),
                    apiKey.Value
                )
            ),
        };
    }
}
