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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using ConfigEntity = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Infrastructure.Platform.Configuration;

/// <summary>
/// The one place the platform's OAuth app credentials are resolved (the onboarding keystone). Reads the
/// wizard-vaulted system <c>Configuration</c> rows (<c>BroadcasterId == null</c>, <c>Key = "{provider}.client_id"</c>
/// plain / <c>"{provider}.client_secret"</c> sealed) FIRST, then falls back to <c>{Provider}:ClientId/ClientSecret</c>
/// from <see cref="IConfiguration"/> (env / appsettings). Every secret is sealed/opened under the AAD
/// <c>("system", provider, field)</c> — a sealed value for one provider can never be opened as another's, and a
/// raw DB read yields only sealed bytes.
///
/// Opens a dedicated <see cref="IServiceScope"/> per read so that the credential lookup never shares a
/// <see cref="IApplicationDbContext"/> instance with the caller. This prevents the "second operation started"
/// concurrency exception that fires when a token refresh is triggered mid-query inside a Helix transport call.
/// </summary>
public sealed class SystemCredentialsProvider(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration
) : ISystemCredentialsProvider
{
    public async Task<SystemAppCredentials?> GetAsync(
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        string section = ConfigSectionFor(provider);

        string? clientId = await GetClientIdAsync(provider, cancellationToken);
        if (string.IsNullOrWhiteSpace(clientId))
            return null;

        // Both fields must be present — GetAsync signals "fully configured" (client id + secret). If the
        // DB secret is present but undecryptable (stale after ENCRYPTION_KEY rotation), treat it as absent.
        // Callers that only need the client id (e.g. device-code flows) use GetClientIdAsync instead.
        string? clientSecret =
            await ReadConfigAsync($"{provider}.client_secret", cancellationToken)
            ?? configuration[$"{section}:ClientSecret"];

        if (string.IsNullOrWhiteSpace(clientSecret))
            return null;

        return new(clientId, clientSecret);
    }

    public async Task<string?> GetClientIdAsync(
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        // A blank row is an unset one, so it never hides the configured id.
        string? saved = await ReadConfigAsync($"{provider}.client_id", cancellationToken);
        return string.IsNullOrWhiteSpace(saved) switch
        {
            true => configuration[$"{ConfigSectionFor(provider)}:ClientId"],
            false => saved,
        };
    }

    public async Task<string?> GetValueAsync(
        string provider,
        string field,
        CancellationToken cancellationToken = default
    )
    {
        string? value = await ReadConfigAsync($"{provider}.{field}", cancellationToken);
        if (!string.IsNullOrWhiteSpace(value))
            return value;

        string section = ConfigSectionFor(provider);
        return configuration[$"{section}:{PascalCase(field)}"];
    }

    public async Task<bool> IsAppDecisionRecordedAsync(
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        // BYOC: a DB-vaulted client id row is itself the recorded decision — never the config/env fallback
        // (the shipped public client), which is an incidental default, not a choice the operator made.
        string? byocClientId = await ReadConfigAsync($"{provider}.client_id", cancellationToken);
        if (!string.IsNullOrWhiteSpace(byocClientId))
            return true;

        // The explicit "use the shared app" choice, recorded by the setup endpoint when the operator clicks it.
        string? decision = await ReadConfigAsync($"{provider}.app_decision", cancellationToken);
        return decision == SharedAppDecision;
    }

    /// <summary>The recorded value of a <c>"{provider}.app_decision"</c> row when the shared app was chosen.</summary>
    public const string SharedAppDecision = "shared";

    /// <summary>
    /// Reads one system-scoped <c>Configuration</c> row: a sealed <see cref="ConfigEntity.SecureValue"/> is
    /// opened under the row's AAD; otherwise the plain <see cref="ConfigEntity.Value"/> is returned. Null when
    /// the row is absent or the sealed value fails to open (crypto-shredded / tampered) — never throws.
    ///
    /// Uses a fresh scope so that this DB read never races with the caller's in-flight DbContext operations.
    /// </summary>
    public async Task<string?> ReadConfigAsync(string key, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ITokenProtector protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();

        ConfigEntity? cfg = await db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == null && c.Key == key,
            cancellationToken
        );
        if (cfg is null)
            return null;

        return (cfg.SecureValue is not null) switch
        {
            true => await protector.TryUnprotectAsync(
                cfg.SecureValue,
                ContextFor(key),
                cancellationToken
            ),
            false => cfg.Value,
        };
    }

    /// <summary>
    /// The AAD for a system-scoped secret: subject <c>"system"</c>, the provider, and the field. Binding each
    /// sealed value to its provider + field is what stops a sealed <c>spotify.client_secret</c> being opened as
    /// <c>twitch</c>'s. Mirrors the key shape the setup endpoints write (<c>"{provider}.{field}"</c>).
    /// </summary>
    public static TokenProtectionContext ContextFor(string key)
    {
        int dot = key.IndexOf('.');
        return new("system", dot > 0 ? key[..dot] : "system", dot > 0 ? key[(dot + 1)..] : key);
    }

    // appsettings sections are PascalCase (Twitch / Spotify / YouTube / Discord); the provider tokens are
    // lower-case. youtube → YouTube is the one non-titlecase mapping.
    private static string ConfigSectionFor(string provider) =>
        provider switch
        {
            "youtube" => "YouTube",
            _ => PascalCase(provider),
        };

    // Fields are snake_case (bot_token); config keys are PascalCase (Discord:BotToken, from Discord__BotToken).
    private static string PascalCase(string value) =>
        string.Concat(
            value
                .Split('_', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => char.ToUpperInvariant(part[0]) + part[1..])
        );
}
