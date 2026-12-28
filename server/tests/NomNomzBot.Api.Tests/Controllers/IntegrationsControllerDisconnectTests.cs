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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Platform.Transport;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// S036c-c — proves the two disconnect paths <c>IntegrationsController.Disconnect</c> now serves. YouTube
/// custody moved off the legacy <c>Service</c> row into <see cref="IIntegrationTokenVault"/> (S036c); before
/// this slice the generic <c>DELETE /integrations/{id}</c> fell back to a <c>Service</c>-row lookup for any
/// provider not special-cased, which was a silent no-op/404 for YouTube post-migration since no YouTube
/// <c>Service</c> row is ever created any more. Spotify still mirrors into the legacy <c>Service</c> row
/// (identity-auth §3.4 NOTE), so it is the regression case proving the generic Service-row fallback still
/// works unchanged for the providers it already handled.
/// </summary>
public sealed class IntegrationsControllerDisconnectTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    /// <summary>
    /// Seeds the owning <see cref="Channel"/> row. Both <c>Service.BroadcasterId</c> and
    /// <c>IntegrationConnection.BroadcasterId</c> carry a real <c>[ForeignKey]</c> to <c>Channel</c>, so an
    /// integration row for a channel that does not exist is rejected by the database. The EF InMemory provider
    /// this suite used to run on ignored foreign keys entirely and happily persisted the orphan; on the real
    /// relational harness the insert fails with "FOREIGN KEY constraint failed" — the production code was never
    /// wrong, the fixture was simply seeding a shape the real schema forbids.
    /// </summary>
    private static async Task SeedOwningChannelAsync(
        IntegrationsControllerDisconnectTestDbContext db
    )
    {
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "770011",
                Name = "integrationstreamer",
                NameNormalized = "integrationstreamer",
                IsOnboarded = true,
            }
        );
        await db.SaveChangesAsync();
    }

    private static IntegrationsController Build(
        IApplicationDbContext db,
        IIntegrationTokenVault vault,
        ITwitchEventSubService? eventSub = null,
        IAuthService? auth = null,
        IProviderTokenRevocationService? providerRevocation = null,
        IChannelTokenRevocationService? channelRevocation = null
    ) =>
        new(
            db,
            new ConfigurationBuilder().Build(),
            new NoopDiscordGuildService(),
            new NoopIntegrationStatusService(),
            new NoopChannelSpotifyCredentialsService(),
            vault,
            new NoopIntegrationBlastRadiusService(),
            new StreamingPlatformService(db, eventSub ?? EventSub()),
            auth ?? Substitute.For<IAuthService>(),
            providerRevocation ?? Substitute.For<IProviderTokenRevocationService>(),
            channelRevocation ?? Substitute.For<IChannelTokenRevocationService>()
        );

    private static ITwitchEventSubService EventSub()
    {
        ITwitchEventSubService eventSub = Substitute.For<ITwitchEventSubService>();
        eventSub
            .UnsubscribeAllAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        return eventSub;
    }

    private static async Task ConnectAsync(IIntegrationTokenVault vault, string provider)
    {
        Result<IntegrationConnectionDto> connected = await vault.UpsertConnectionAsync(
            new(Tenant, provider, $"{provider}-1", "streamer", [], null, false, null, null)
        );
        connected.IsSuccess.Should().BeTrue();
    }

    // Stoney 2026-12-07: "it should be gated to at least one streaming platform. But the user should be able
    // to disconnect Twitch if they have YouTube connected".
    [Fact]
    public async Task Disconnect_twitch_with_youtube_connected_ends_the_events_and_the_login()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        await SeedOwningChannelAsync(db);
        RecordingIntegrationTokenVault vault = new(db);
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.Twitch);
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.YouTube);
        ITwitchEventSubService eventSub = EventSub();

        IActionResult result = await Build(db, vault, eventSub)
            .Disconnect(Tenant.ToString(), "twitch", CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
        await eventSub.Received(1).UnsubscribeAllAsync(Tenant, Arg.Any<CancellationToken>());
        Dictionary<string, string> states = await db.IntegrationConnections.ToDictionaryAsync(
            c => c.Provider,
            c => c.Status
        );
        states["twitch"].Should().Be(AuthEnums.IntegrationStatus.Revoked);
        states["youtube"].Should().Be(AuthEnums.IntegrationStatus.Connected);

        // With Twitch gone the channel has no Twitch side, so nothing can chat or subscribe there.
        (await new TwitchIdentityResolver(db).GetTwitchChannelIdAsync(Tenant))
            .Should()
            .BeNull();
    }

    /// <summary>The provider is told to revoke the token first, then the vault removes it locally.</summary>
    [Theory]
    [InlineData("twitch")]
    [InlineData("spotify")]
    public async Task Disconnect_revokes_at_the_provider_before_the_vault_revoke(string provider)
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        await SeedOwningChannelAsync(db);
        RecordingIntegrationTokenVault vault = new(db);
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.YouTube);
        await ConnectAsync(vault, provider);
        Guid connectionId = await db
            .IntegrationConnections.Where(c => c.Provider == provider)
            .Select(c => c.Id)
            .SingleAsync();
        List<int> vaultRevokesAtCall = [];
        IProviderTokenRevocationService providerRevocation =
            Substitute.For<IProviderTokenRevocationService>();
        providerRevocation
            .RevokeAtProviderAsync(Tenant, connectionId, provider, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                vaultRevokesAtCall.Add(vault.RevokeCalls.Count);
                return Task.FromResult(Result.Failure("refused", "PROVIDER_REVOKE_FAILED"));
            });

        IActionResult result = await Build(db, vault, providerRevocation: providerRevocation)
            .Disconnect(Tenant.ToString(), provider, CancellationToken.None);

        // A provider that refuses never blocks the local removal.
        result.Should().BeOfType<NoContentResult>();
        vaultRevokesAtCall.Should().Equal(0);
        vault.RevokeCalls.Should().Equal(connectionId);
    }

    [Fact]
    public async Task The_kill_switch_endpoint_revokes_every_token_of_the_channel_and_returns_the_report()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        IChannelTokenRevocationService channelRevocation =
            Substitute.For<IChannelTokenRevocationService>();
        channelRevocation
            .RevokeAllAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ChannelTokenRevocationDto(3, ["kick"])));

        IActionResult result = await Build(
                db,
                new RecordingIntegrationTokenVault(db),
                channelRevocation: channelRevocation
            )
            .RevokeAllTokens(Tenant.ToString(), CancellationToken.None);

        StatusResponseDto<ChannelTokenRevocationDto> body = result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<ChannelTokenRevocationDto>>()
            .Subject;
        body.Data.Should().BeEquivalentTo(new ChannelTokenRevocationDto(3, ["kick"]));
        await channelRevocation.Received(1).RevokeAllAsync(Tenant, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("twitch")]
    [InlineData("youtube")]
    public async Task The_last_streaming_platform_stays_connected(string provider)
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        await SeedOwningChannelAsync(db);
        RecordingIntegrationTokenVault vault = new(db);
        await ConnectAsync(vault, provider);
        // Spotify is no streaming platform, so it does not count.
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.Spotify);
        ITwitchEventSubService eventSub = EventSub();

        IActionResult result = await Build(db, vault, eventSub)
            .Disconnect(Tenant.ToString(), provider, CancellationToken.None);

        result.Should().BeAssignableTo<ObjectResult>().Which.StatusCode.Should().Be(409);
        vault.RevokeCalls.Should().BeEmpty();
        await eventSub
            .DidNotReceive()
            .UnsubscribeAllAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        (await new TwitchIdentityResolver(db).GetTwitchChannelIdAsync(Tenant))
            .Should()
            .Be("770011");
    }

    [Fact]
    public async Task Disconnect_custom_bot_goes_through_the_bot_authorization()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        IAuthService auth = Substitute.For<IAuthService>();
        auth.DisconnectChannelBotAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Failure("No bot.", "NOT_FOUND"));

        IActionResult result = await Build(db, new RecordingIntegrationTokenVault(db), auth: auth)
            .Disconnect(Tenant.ToString(), "custom_bot", CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>("the real disconnect decides the answer");
    }

    /// <summary>The disconnect tests exercise the delete path only; the preview seam is proven separately.</summary>
    private sealed class NoopIntegrationBlastRadiusService : IIntegrationBlastRadiusService
    {
        public Task<Result<BlastRadiusDto>> GetDisconnectBlastRadiusAsync(
            Guid broadcasterId,
            string integrationId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Disconnect_youtube_revokes_the_vaulted_connection_and_it_stops_reading_back_as_connected()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        await SeedOwningChannelAsync(db);
        RecordingIntegrationTokenVault vault = new(db);
        IntegrationsController controller = Build(db, vault);

        Result<IntegrationConnectionDto> upsert = await vault.UpsertConnectionAsync(
            new(
                BroadcasterId: Tenant,
                Provider: AuthEnums.IntegrationProvider.YouTube,
                ProviderAccountId: "yt-external-1",
                ProviderAccountName: "yt-streamer",
                Scopes: ["https://www.googleapis.com/auth/youtube.readonly"],
                ClientId: null,
                IsByok: false,
                ConnectedByUserId: null,
                SettingsJson: null
            )
        );
        upsert.IsSuccess.Should().BeTrue();
        Guid connectionId = upsert.Value.Id;
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.Twitch);

        IActionResult result = await controller.Disconnect(
            Tenant.ToString(),
            "youtube",
            CancellationToken.None
        );

        result.Should().BeOfType<NoContentResult>();

        IntegrationConnection? afterDisconnect = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == connectionId);
        afterDisconnect.Should().NotBeNull();
        afterDisconnect.Status.Should().Be(AuthEnums.IntegrationStatus.Revoked);

        // A subsequent resolve (the same query YouTubeAccessTokenProvider/IntegrationStatusService run)
        // no longer finds a non-revoked connection — YouTube reads back as disconnected.
        bool stillResolvesAsConnected = await db.IntegrationConnections.AnyAsync(c =>
            c.BroadcasterId == Tenant
            && c.Provider == AuthEnums.IntegrationProvider.YouTube
            && c.Status != AuthEnums.IntegrationStatus.Revoked
        );
        stillResolvesAsConnected.Should().BeFalse();
    }

    [Fact]
    public async Task Disconnect_youtube_with_no_connection_returns_not_found_without_touching_the_vault()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        RecordingIntegrationTokenVault vault = new(db);
        IntegrationsController controller = Build(db, vault);

        IActionResult result = await controller.Disconnect(
            Tenant.ToString(),
            "youtube",
            CancellationToken.None
        );

        result.Should().BeOfType<NotFoundObjectResult>();
        vault.RevokeCalls.Should().BeEmpty();
    }

    /// <summary>The bot plays music with the vaulted login; the <c>Service</c> row is only a copy of it.</summary>
    [Fact]
    public async Task Disconnect_spotify_removes_the_vaulted_login_and_its_legacy_copy()
    {
        IntegrationsControllerDisconnectTestDbContext db =
            IntegrationsControllerDisconnectTestDbContext.New();
        await SeedOwningChannelAsync(db);
        db.Services.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                Name = "spotify",
                BroadcasterId = Tenant,
                AccessToken = "spotify-access",
                RefreshToken = "spotify-refresh",
            }
        );
        await db.SaveChangesAsync();

        RecordingIntegrationTokenVault vault = new(db);
        await ConnectAsync(vault, AuthEnums.IntegrationProvider.Spotify);
        IntegrationsController controller = Build(db, vault);

        IActionResult result = await controller.Disconnect(
            Tenant.ToString(),
            "spotify",
            CancellationToken.None
        );

        result.Should().BeOfType<NoContentResult>();

        bool stillPresent = await db.Services.AnyAsync(s =>
            s.BroadcasterId == Tenant && s.Name == "spotify"
        );
        stillPresent.Should().BeFalse();
        vault.RevokeCalls.Should().ContainSingle();
    }

    /// <summary>The Kick page shows the main channel's Discord server, so its disconnect says where to go.</summary>
    [Fact]
    public async Task Disconnect_discord_on_a_linked_channel_is_refused_and_the_server_stays()
    {
        await using SqliteConnection database = new("DataSource=:memory:");
        await database.OpenAsync();
        await using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(database).Options
        );
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        Guid owner = Guid.CreateVersion7();
        Guid kick = Guid.CreateVersion7();
        db.Channels.AddRange(
            OwnedChannel(Tenant, owner, AuthEnums.Platform.Twitch),
            OwnedChannel(kick, owner, AuthEnums.Platform.Kick)
        );
        db.DiscordGuildConnections.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                GuildId = "guild-1",
            }
        );
        await db.SaveChangesAsync();

        IActionResult result = await Build(db, Substitute.For<IIntegrationTokenVault>())
            .Disconnect(kick.ToString(), "discord", CancellationToken.None);

        StatusResponseDto<object> body = result
            .Should()
            .BeOfType<ConflictObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Subject;
        body.Code.Should().Be("DISCORD_ON_MAIN_CHANNEL");
        body.Message.Should()
            .Be("Discord is linked to your main channel. Open that channel to disconnect it.");
        (await db.DiscordGuildConnections.CountAsync()).Should().Be(1);
    }

    private static Channel OwnedChannel(Guid id, Guid owner, string provider) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Provider = provider,
            ExternalChannelId = provider,
            Name = provider,
            NameNormalized = provider,
            OverlayToken = id.ToString("N"),
        };

    /// <summary>The real vault on the production context: a disconnect leaves no stored sign-in behind.</summary>
    [Fact]
    public async Task Disconnect_through_the_real_vault_keeps_no_token_cipher()
    {
        await using SqliteConnection database = new("DataSource=:memory:");
        await database.OpenAsync();
        await using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(database)
                .AddInterceptors(
                    new SoftDeleteInterceptor(
                        TimeProvider.System,
                        Substitute.For<ICurrentUserService>()
                    )
                )
                .Options
        );
        await db.Database.EnsureCreatedAsync();
        Guid owner = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = owner,
                TwitchUserId = "770011",
                Username = "integrationstreamer",
                UsernameNormalized = "integrationstreamer",
                DisplayName = "IntegrationStreamer",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = owner,
                TwitchChannelId = "770011",
                Name = "integrationstreamer",
                NameNormalized = "integrationstreamer",
            }
        );
        IntegrationConnection connection = new()
        {
            BroadcasterId = Tenant,
            Provider = AuthEnums.IntegrationProvider.Spotify,
            Status = AuthEnums.IntegrationStatus.Connected,
        };
        db.IntegrationConnections.Add(connection);
        db.IntegrationTokens.Add(
            new()
            {
                ConnectionId = connection.Id,
                TokenType = "access",
                CipherText = "sealed:access",
            }
        );
        await db.SaveChangesAsync();
        IntegrationTokenVault vault = new(
            db,
            Substitute.For<ITokenProtector>(),
            Substitute.For<ISubjectKeyService>(),
            Substitute.For<IScopeGrantService>(),
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );

        IActionResult result = await Build(db, vault)
            .Disconnect(Tenant.ToString(), "spotify", CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
        IntegrationToken stored = await db
            .IntegrationTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        stored.DeletedAt.Should().NotBeNull();
        stored.CipherText.Should().BeEmpty();
    }

    /// <summary>Records every call so a test can assert exactly which path the controller took.</summary>
    private sealed class RecordingIntegrationTokenVault(
        IntegrationsControllerDisconnectTestDbContext db
    ) : IIntegrationTokenVault
    {
        public List<Guid> RevokeCalls { get; } = [];

        public async Task<Result<IntegrationConnectionDto>> UpsertConnectionAsync(
            UpsertConnectionDto request,
            CancellationToken cancellationToken = default
        )
        {
            IntegrationConnection connection = new()
            {
                BroadcasterId = request.BroadcasterId,
                Provider = request.Provider,
                ProviderAccountId = request.ProviderAccountId,
                ProviderAccountName = request.ProviderAccountName,
                Status = AuthEnums.IntegrationStatus.Connected,
                Scopes = [.. request.Scopes],
                ClientId = request.ClientId,
                IsByok = request.IsByok,
                ConnectedByUserId = request.ConnectedByUserId,
            };
            db.IntegrationConnections.Add(connection);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(
                new IntegrationConnectionDto(
                    connection.Id,
                    connection.BroadcasterId,
                    connection.Provider,
                    connection.ProviderAccountId,
                    connection.ProviderAccountName,
                    connection.Status,
                    connection.Scopes,
                    connection.IsByok,
                    connection.ConnectedAt,
                    connection.LastRefreshedAt,
                    connection.ConsecutiveFailureCount
                )
            );
        }

        public Task<Result> StoreTokensAsync(
            Guid connectionId,
            StoreTokensDto tokens,
            IReadOnlyList<string>? grantedScopes = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<DecryptedTokenDto>> GetAccessTokenAsync(
            Guid connectionId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<DecryptedTokenDto>> GetRefreshTokenAsync(
            Guid connectionId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> MarkRefreshFailureAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> MarkRefreshRefusedAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> MarkTransientRefreshFailureAsync(
            Guid connectionId,
            string error,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public async Task<Result> RevokeConnectionAsync(
            Guid connectionId,
            string reason,
            CancellationToken cancellationToken = default
        )
        {
            RevokeCalls.Add(connectionId);
            IntegrationConnection? connection = await db
                .IntegrationConnections.IgnoreQueryFilters()
                .FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
            if (connection is null)
                return Result.Success();

            connection.Status = AuthEnums.IntegrationStatus.Revoked;
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        public Task<Result<IReadOnlyList<IntegrationConnectionDto>>> ListConnectionsAsync(
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    private sealed class NoopDiscordGuildService : IDiscordGuildService
    {
        public Task<Result<IReadOnlyList<DiscordGuildConnectionDto>>> GetConnectionsAsync(
            Guid broadcasterId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result<DiscordGuildConnectionDto>> GetConnectionAsync(
            Guid broadcasterId,
            Guid connectionId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result<DiscordGuildConnectionDto>> UpsertFromOAuthAsync(
            Guid broadcasterId,
            DiscordGuildOAuthResult oauth,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result> RevokeServerConsentAsync(
            Guid broadcasterId,
            Guid connectionId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result> SetStreamerEnabledAsync(
            Guid broadcasterId,
            Guid connectionId,
            bool enabled,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result> SetPostLiveMembersAsync(
            Guid broadcasterId,
            Guid connectionId,
            bool enabled,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result> DisconnectAsync(
            Guid broadcasterId,
            Guid connectionId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result<bool>> IsLinkActiveAsync(
            Guid broadcasterId,
            Guid connectionId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<Result<BlastRadiusDto>> GetDisconnectBlastRadiusAsync(
            Guid broadcasterId,
            Guid connectionId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();
    }

    private sealed class NoopIntegrationStatusService : IIntegrationStatusService
    {
        public Task<Result<List<ChannelIntegrationDto>>> GetStatusesAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    private sealed class NoopChannelSpotifyCredentialsService : IChannelSpotifyCredentialsService
    {
        public Task<Result<ChannelSpotifyCredentialsDto>> GetAsync(
            Guid channelId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<ChannelSpotifyCredentialsDto>> SetAsync(
            Guid channelId,
            SetChannelSpotifyCredentialsDto request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<ChannelSpotifyCredentialsDto>> ClearAsync(
            Guid channelId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}
