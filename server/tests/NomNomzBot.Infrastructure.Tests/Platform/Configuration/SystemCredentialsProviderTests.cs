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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Infrastructure.Platform.Configuration;
using NomNomzBot.Infrastructure.Tests.Identity;
using ConfigEntity = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Infrastructure.Tests.Platform.Configuration;

/// <summary>
/// Proves the onboarding keystone's single resolution path (the bug fix): the wizard-vaulted DB rows win over
/// env/appsettings; an unconfigured provider resolves to env; neither source → null; the client secret is
/// sealed under an AAD bound to its provider + field so it can never be opened as another provider's; and a
/// raw DB read yields only sealed bytes. Uses the focused auth context + the REAL token protector — no stub.
/// </summary>
public sealed class SystemCredentialsProviderTests
{
    private static IConfiguration Config(params (string Key, string Value)[] entries) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(entries.ToDictionary(e => e.Key, e => (string?)e.Value))
            .Build();

    private static (
        SystemCredentialsProvider Provider,
        AuthDbContext Db,
        ITokenProtector Protector
    ) Build(IConfiguration config)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(db, out _);
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton(protector);
        ServiceProvider sp = services.BuildServiceProvider();
        SystemCredentialsProvider provider = new(
            sp.GetRequiredService<IServiceScopeFactory>(),
            config
        );
        return (provider, db, protector);
    }

    /// <summary>Seal + persist a system-scoped secret row exactly as the setup endpoint does.</summary>
    private static async Task SeedSecretAsync(
        AuthDbContext db,
        ITokenProtector protector,
        string key,
        string plaintextSecret,
        string? plainId = null
    )
    {
        if (plainId is not null)
        {
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = null,
                    Key = key.Replace("client_secret", "client_id"),
                    Value = plainId,
                }
            );
        }

        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = key,
                SecureValue = await protector.ProtectAsync(
                    plaintextSecret,
                    SystemCredentialsProvider.ContextFor(key)
                ),
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetAsync_PrefersDbVaultedCredentials_OverEnv()
    {
        IConfiguration config = Config(
            ("Twitch:ClientId", "env-client-id"),
            ("Twitch:ClientSecret", "env-secret")
        );
        (SystemCredentialsProvider provider, AuthDbContext db, ITokenProtector protector) = Build(
            config
        );
        await SeedSecretAsync(
            db,
            protector,
            "twitch.client_secret",
            "db-secret",
            plainId: "db-client-id"
        );

        SystemAppCredentials? creds = await provider.GetAsync("twitch");

        creds.Should().NotBeNull();
        creds.ClientId.Should().Be("db-client-id");
        creds.ClientSecret.Should().Be("db-secret");
    }

    [Fact]
    public async Task A_blank_override_still_resolves_the_shipped_client_id()
    {
        IConfigurationRoot config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["Twitch:ClientId"] = "shipped-id" }
            )
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Twitch:ClientId"] = "" })
            .Build();
        config.IgnoreBlankOverride("Twitch:ClientId");
        (SystemCredentialsProvider provider, _, _) = Build(config);

        string? clientId = await provider.GetClientIdAsync("twitch");

        clientId.Should().Be("shipped-id");
    }

    [Fact]
    public async Task GetAsync_FallsBackToEnv_WhenNoDbRows()
    {
        IConfiguration config = Config(
            ("Spotify:ClientId", "env-spotify-id"),
            ("Spotify:ClientSecret", "env-spotify-secret")
        );
        (SystemCredentialsProvider provider, _, _) = Build(config);

        SystemAppCredentials? creds = await provider.GetAsync("spotify");

        creds.Should().NotBeNull();
        creds.ClientId.Should().Be("env-spotify-id");
        creds.ClientSecret.Should().Be("env-spotify-secret");
    }

    [Fact]
    public async Task GetAsync_ReturnsNull_WhenNeitherSourceConfiguresBothFields()
    {
        // Only an id in config, no secret anywhere → not configured.
        IConfiguration config = Config(("Discord:ClientId", "only-an-id"));
        (SystemCredentialsProvider provider, _, _) = Build(config);

        (await provider.GetAsync("discord")).Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_ResolvesYouTube_FromTheYouTubeConfigSection()
    {
        IConfiguration config = Config(
            ("YouTube:ClientId", "yt-id"),
            ("YouTube:ClientSecret", "yt-secret")
        );
        (SystemCredentialsProvider provider, _, _) = Build(config);

        SystemAppCredentials? creds = await provider.GetAsync("youtube");

        creds.Should().NotBeNull();
        creds.ClientId.Should().Be("yt-id");
    }

    [Fact]
    public async Task RawDbRead_YieldsOnlySealedBytes_NotThePlaintextSecret()
    {
        (SystemCredentialsProvider provider, AuthDbContext db, ITokenProtector protector) = Build(
            Config()
        );
        await SeedSecretAsync(
            db,
            protector,
            "twitch.client_secret",
            "super-secret",
            plainId: "the-id"
        );

        // A raw read of the stored column must never expose the plaintext.
        ConfigEntity row = db.Configurations.Single(c => c.Key == "twitch.client_secret");
        row.SecureValue.Should().NotBeNullOrEmpty();
        row.SecureValue.Should().NotContain("super-secret");

        // The provider opens it back under the correct AAD.
        (await provider.GetAsync("twitch"))!
            .ClientSecret.Should()
            .Be("super-secret");
    }

    [Fact]
    public async Task AadBinding_RejectsCrossProviderUnprotect()
    {
        (SystemCredentialsProvider provider, AuthDbContext db, ITokenProtector protector) = Build(
            Config()
        );

        // Seal a value as SPOTIFY's secret, but store it under TWITCH's key (the cross-provider transplant a
        // raw-DB attacker would attempt). The AAD is bound to ("system", provider, field), so opening under
        // the twitch key fails closed — the provider returns the row as not-configured, never the spotify secret.
        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = "twitch.client_id",
                Value = "id",
            }
        );
        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = "twitch.client_secret",
                SecureValue = await protector.ProtectAsync(
                    "spotify-only-secret",
                    SystemCredentialsProvider.ContextFor("spotify.client_secret")
                ),
            }
        );
        await db.SaveChangesAsync();

        // The transplanted secret cannot be opened under twitch's AAD → both-fields-not-present → null.
        (await provider.GetAsync("twitch"))
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task GetValueAsync_DbValueWinsOverConfig()
    {
        IConfiguration config = Config(("Twitch:BotUsername", "config-bot"));
        (SystemCredentialsProvider provider, AuthDbContext db, _) = Build(config);
        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = "twitch.bot_username",
                Value = "db-bot",
            }
        );
        await db.SaveChangesAsync();

        (await provider.GetValueAsync("twitch", "bot_username")).Should().Be("db-bot");
    }

    /// <summary>
    /// With no DB row, a snake_case field resolves to the PascalCase key the compose env vars produce
    /// (<c>Discord__BotToken</c> → <c>Discord:BotToken</c>), not to <c>Discord:Bot_token</c>.
    /// </summary>
    [Theory]
    [InlineData("discord", "bot_token", "Discord:BotToken")]
    [InlineData("youtube", "api_key", "YouTube:ApiKey")]
    [InlineData("twitch", "bot_username", "Twitch:BotUsername")]
    [InlineData("twitch", "client_id", "Twitch:ClientId")]
    public async Task GetValueAsync_FallsBackToThePascalCaseConfigKey(
        string providerName,
        string field,
        string configKey
    )
    {
        IConfiguration config = Config((configKey, "from-config"));
        (SystemCredentialsProvider provider, _, _) = Build(config);

        (await provider.GetValueAsync(providerName, field)).Should().Be("from-config");
    }

    [Fact]
    public async Task IsAppDecisionRecordedAsync_IsFalse_OnAConfigOnlyClientId_WithNoDbRow()
    {
        // THE REPRODUCED BUG's root cause: the shipped public client id resolving from config ALONE (no DB
        // row, no explicit decision) must never read as a recorded decision.
        IConfiguration config = Config(("Twitch:ClientId", "shipped-public-client-id"));
        (SystemCredentialsProvider provider, _, _) = Build(config);

        (await provider.IsAppDecisionRecordedAsync("twitch")).Should().BeFalse();
    }

    [Fact]
    public async Task IsAppDecisionRecordedAsync_IsTrue_OnceAByocClientIdRowIsStored()
    {
        (SystemCredentialsProvider provider, AuthDbContext db, _) = Build(Config());
        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = "twitch.client_id",
                Value = "byoc-client-id",
            }
        );
        await db.SaveChangesAsync();

        (await provider.IsAppDecisionRecordedAsync("twitch")).Should().BeTrue();
    }

    [Fact]
    public async Task IsAppDecisionRecordedAsync_IsTrue_OnceTheSharedAppDecisionIsStored()
    {
        IConfiguration config = Config(("Twitch:ClientId", "shipped-public-client-id"));
        (SystemCredentialsProvider provider, AuthDbContext db, _) = Build(config);
        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = "twitch.app_decision",
                Value = SystemCredentialsProvider.SharedAppDecision,
            }
        );
        await db.SaveChangesAsync();

        (await provider.IsAppDecisionRecordedAsync("twitch")).Should().BeTrue();
    }

    [Fact]
    public async Task IsAppDecisionRecordedAsync_IsFalse_WithNeitherRowNorAnyConfig()
    {
        (SystemCredentialsProvider provider, _, _) = Build(Config());

        (await provider.IsAppDecisionRecordedAsync("twitch")).Should().BeFalse();
    }
}
