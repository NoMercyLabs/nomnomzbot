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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// Proves the channel kill switch: every stored token of ONE channel is taken back (at the provider first,
/// then locally), a provider that refuses is reported and never blocks the local removal, and another
/// channel's connections stay connected.
/// </summary>
public sealed class ChannelTokenRevocationServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000fa");
    private static readonly Guid OtherTenant = Guid.Parse("0192a000-0000-7000-8000-0000000000fb");

    [Fact]
    public async Task RevokeAll_forgets_who_speaks_so_a_streamer_who_returns_is_asked_again()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IIntegrationTokenVault vault = NewVault(db);
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Guid.NewGuid(),
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "181",
                ExternalChannelId = "181",
                BotChoice = AuthEnums.BotChoice.Own,
            }
        );
        await db.SaveChangesAsync();
        ChannelTokenRevocationService service = NewService(
            db,
            vault,
            new RecordingProviderRevocation(db, vault),
            Substitute.For<IDiscordGuildService>()
        );

        await service.RevokeAllAsync(Tenant);

        (await db.Channels.AsNoTracking().SingleAsync(c => c.Id == Tenant))
            .BotChoice.Should()
            .BeNull();
    }

    [Fact]
    public async Task RevokeAll_takes_back_every_token_of_the_channel_and_reports_the_provider_that_refused()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IIntegrationTokenVault vault = NewVault(db);
        Guid twitch = await ConnectAsync(vault, Tenant, AuthEnums.IntegrationProvider.Twitch);
        Guid kick = await ConnectAsync(vault, Tenant, AuthEnums.IntegrationProvider.Kick);
        Guid spotify = await ConnectAsync(vault, Tenant, AuthEnums.IntegrationProvider.Spotify);
        Guid otherChannel = await ConnectAsync(
            vault,
            OtherTenant,
            AuthEnums.IntegrationProvider.Twitch
        );
        db.Services.Add(
            new()
            {
                Name = "spotify",
                BroadcasterId = Tenant,
                AccessToken = "legacy-access",
                RefreshToken = "legacy-refresh",
                TokenExpiry = DateTime.UtcNow.AddHours(1),
                Enabled = true,
            }
        );
        Guid guildLinkId = Guid.CreateVersion7();
        db.DiscordGuildConnections.Add(
            new()
            {
                Id = guildLinkId,
                BroadcasterId = Tenant,
                GuildId = "guild-1",
            }
        );
        await db.SaveChangesAsync();
        RecordingProviderRevocation providerRevocation = new(db, vault);
        IDiscordGuildService discord = Substitute.For<IDiscordGuildService>();
        discord
            .DisconnectAsync(Tenant, guildLinkId, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        ChannelTokenRevocationService service = NewService(db, vault, providerRevocation, discord);

        Result<ChannelTokenRevocationDto> result = await service.RevokeAllAsync(Tenant);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.ConnectionsRevoked.Should()
            .Be(4, "three vault connections and one Discord server");
        result
            .Value.ProviderRevokeFailures.Should()
            .BeEquivalentTo([AuthEnums.IntegrationProvider.Kick]);

        // The provider was asked first: at that moment the token was still readable and connected.
        providerRevocation
            .Calls.Should()
            .BeEquivalentTo([
                new RevokeCall(
                    AuthEnums.IntegrationProvider.Twitch,
                    AuthEnums.IntegrationStatus.Connected,
                    true
                ),
                new RevokeCall(
                    AuthEnums.IntegrationProvider.Kick,
                    AuthEnums.IntegrationStatus.Connected,
                    true
                ),
                new RevokeCall(
                    AuthEnums.IntegrationProvider.Spotify,
                    AuthEnums.IntegrationStatus.Connected,
                    true
                ),
            ]);

        // Locally every connection of the channel is revoked and its token can no longer be read, also kick,
        // whose provider call failed.
        foreach (Guid connectionId in new[] { twitch, kick, spotify })
        {
            (await StatusAsync(db, connectionId)).Should().Be(AuthEnums.IntegrationStatus.Revoked);
            (await vault.GetAccessTokenAsync(connectionId)).IsFailure.Should().BeTrue();
        }

        // The Discord server went through the Discord disconnect.
        await discord
            .Received(1)
            .DisconnectAsync(Tenant, guildLinkId, Arg.Any<CancellationToken>());

        // The legacy copy of the tokens is cleared.
        Service legacy = await db
            .Services.AsNoTracking()
            .SingleAsync(s => s.BroadcasterId == Tenant);
        legacy.AccessToken.Should().BeNull();
        legacy.RefreshToken.Should().BeNull();
        legacy.TokenExpiry.Should().BeNull();
        legacy.Enabled.Should().BeFalse();

        // Another channel is untouched.
        (await StatusAsync(db, otherChannel))
            .Should()
            .Be(AuthEnums.IntegrationStatus.Connected);
        (await vault.GetAccessTokenAsync(otherChannel)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task RevokeAll_on_a_channel_with_nothing_stored_succeeds_with_a_zero_count()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IIntegrationTokenVault vault = NewVault(db);
        ChannelTokenRevocationService service = NewService(
            db,
            vault,
            new RecordingProviderRevocation(db, vault),
            Substitute.For<IDiscordGuildService>()
        );

        Result<ChannelTokenRevocationDto> result = await service.RevokeAllAsync(Tenant);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ConnectionsRevoked.Should().Be(0);
        result.Value.ProviderRevokeFailures.Should().BeEmpty();
    }

    [Fact]
    public async Task RevokeAll_ends_every_automation_api_token_of_the_channel_and_leaves_other_channels_alone()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IIntegrationTokenVault vault = NewVault(db);
        db.AutomationApiTokens.AddRange(
            AutomationToken(Tenant, "stream-deck", "secret-one"),
            AutomationToken(Tenant, "script", "secret-two"),
            AutomationToken(OtherTenant, "other", "secret-other")
        );
        await db.SaveChangesAsync();
        AutomationTokenAuthenticator authenticator = new(db, TimeProvider.System);
        (await authenticator.AuthenticateAsync("secret-one")).IsSuccess.Should().BeTrue();
        ChannelTokenRevocationService service = NewService(
            db,
            vault,
            new RecordingProviderRevocation(db, vault),
            Substitute.For<IDiscordGuildService>()
        );

        Result<ChannelTokenRevocationDto> result = await service.RevokeAllAsync(Tenant);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await authenticator.AuthenticateAsync("secret-one")).IsFailure.Should().BeTrue();
        (await authenticator.AuthenticateAsync("secret-two")).IsFailure.Should().BeTrue();
        (await authenticator.AuthenticateAsync("secret-other")).IsSuccess.Should().BeTrue();
        List<AutomationApiToken> rows = await db
            .AutomationApiTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(t => t.BroadcasterId == Tenant)
            .ToListAsync();
        rows.Should().OnlyContain(t => t.RevokedAt != null);
    }

    [Fact]
    public async Task RevokeAll_does_not_end_an_account_at_the_service_while_another_channel_uses_it()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IIntegrationTokenVault vault = NewVault(db);
        Guid own = await ConnectAsync(vault, Tenant, AuthEnums.IntegrationProvider.YouTube);
        Guid other = await ConnectAsync(vault, OtherTenant, AuthEnums.IntegrationProvider.YouTube);
        await ConnectAsync(vault, Tenant, AuthEnums.IntegrationProvider.Spotify);
        RecordingProviderRevocation providerRevocation = new(db, vault);
        ChannelTokenRevocationService service = NewService(
            db,
            vault,
            providerRevocation,
            Substitute.For<IDiscordGuildService>()
        );

        Result<ChannelTokenRevocationDto> result = await service.RevokeAllAsync(Tenant);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        providerRevocation
            .Calls.Select(call => call.Provider)
            .Should()
            .Equal(AuthEnums.IntegrationProvider.Spotify);
        (await vault.GetAccessTokenAsync(own)).IsFailure.Should().BeTrue();
        (await vault.GetAccessTokenAsync(other)).IsSuccess.Should().BeTrue();
        result
            .Value.Disconnected.Should()
            .BeEquivalentTo([
                AuthEnums.IntegrationProvider.Spotify,
                AuthEnums.IntegrationProvider.YouTube,
            ]);
    }

    /// <summary>Only the stored tokens: the other links are proven over the real registrations in <see cref="TakeBackAllAccessTests"/>.</summary>
    private static ChannelTokenRevocationService NewService(
        AuthDbContext db,
        IIntegrationTokenVault vault,
        IProviderTokenRevocationService providerRevocation,
        IDiscordGuildService discord
    )
    {
        IAuthService auth = Substitute.For<IAuthService>();
        auth.DisconnectChannelBotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        return new(
            db,
            vault,
            providerRevocation,
            Substitute.For<IKickApiClient>(),
            discord,
            auth,
            [],
            TimeProvider.System,
            NullLogger<ChannelTokenRevocationService>.Instance
        );
    }

    private static AutomationApiToken AutomationToken(
        Guid broadcasterId,
        string name,
        string secret
    ) =>
        new()
        {
            BroadcasterId = broadcasterId,
            Name = name,
            TokenHash = AutomationApiTokenService.HashSecret(secret),
            TokenPrefix = secret[..6],
            CreatedByUserId = Guid.CreateVersion7(),
        };

    private static IIntegrationTokenVault NewVault(AuthDbContext db)
    {
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            db,
            out ISubjectKeyService keys
        );
        return new IntegrationTokenVault(
            db,
            protector,
            keys,
            new PassthroughScopeGrant(),
            new RecordingEventBus(),
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );
    }

    private static async Task<Guid> ConnectAsync(
        IIntegrationTokenVault vault,
        Guid broadcasterId,
        string provider
    )
    {
        Result<IntegrationConnectionDto> connection = await vault.UpsertConnectionAsync(
            new(
                broadcasterId,
                provider,
                $"{provider}-account",
                "streamer",
                [],
                null,
                false,
                null,
                null
            )
        );
        connection.IsSuccess.Should().BeTrue(connection.ErrorMessage);
        Result stored = await vault.StoreTokensAsync(
            connection.Value.Id,
            new($"{provider}-access", $"{provider}-refresh", null, DateTime.UtcNow.AddHours(1))
        );
        stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
        return connection.Value.Id;
    }

    private static Task<string> StatusAsync(AuthDbContext db, Guid connectionId) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.Id == connectionId)
            .Select(c => c.Status)
            .SingleAsync();

    private sealed class PassthroughScopeGrant : IScopeGrantService
    {
        public IReadOnlyList<string> RequiredScopesFor(string featureKey) => [];

        public Task<Result<ScopeGrantState>> EnsureFeatureScopesAsync(
            Guid broadcasterId,
            string featureKey,
            string? baseUrl = null,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success(new ScopeGrantState(true, null, [])));

        public Task<Result<IReadOnlyList<string>>> ReconcileGrantedScopesAsync(
            Guid connectionId,
            IReadOnlyList<string> actualScopes,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Success<IReadOnlyList<string>>([]));
    }

    private sealed record RevokeCall(string Provider, string StatusAtCall, bool TokenReadable);

    /// <summary>Records what state the connection was in when the provider was asked; kick refuses.</summary>
    private sealed class RecordingProviderRevocation(AuthDbContext db, IIntegrationTokenVault vault)
        : IProviderTokenRevocationService
    {
        public List<RevokeCall> Calls { get; } = [];

        public bool CanRevokeAtProvider(string provider) => true;

        public async Task<Result> RevokeAtProviderAsync(
            Guid broadcasterId,
            Guid connectionId,
            string provider,
            CancellationToken cancellationToken = default
        )
        {
            string status = await StatusAsync(db, connectionId);
            Result<DecryptedTokenDto> token = await vault.GetAccessTokenAsync(
                connectionId,
                cancellationToken
            );
            Calls.Add(new(provider, status, token.IsSuccess));
            return (provider == AuthEnums.IntegrationProvider.Kick) switch
            {
                true => Result.Failure("refused", "PROVIDER_REVOKE_FAILED"),
                false => Result.Success(),
            };
        }
    }
}
