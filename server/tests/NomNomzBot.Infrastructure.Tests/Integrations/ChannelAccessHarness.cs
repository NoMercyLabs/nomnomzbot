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

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Supporters.Dtos;
using NomNomzBot.Application.Supporters.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Obs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// The production registrations over a real SQLite file. Only the outside world is faked: the HTTP calls,
/// the OBS and VTube Studio sockets, Twitch EventSub, the app credentials and the clock.
/// </summary>
internal sealed class ChannelAccessHarness : IAsyncDisposable
{
    public const string PatreonSecret = "patreon-signing-secret";
    public const string ShopifySecret = "shopify-signing-secret";
    private const int ObsPort = 4455;
    private const string OutboundHost = "hooks.example.com";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nnz-access-{Guid.NewGuid():N}.db"
    );
    private readonly ServiceProvider _provider;
    private readonly OpenConnectionLedger _ledger = new();

    public FakeTimeProvider Clock { get; } = new(new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public ProviderEndpoints Providers { get; } = new();

    private ChannelAccessHarness(Action<IServiceCollection>? overrides)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["Deployment:Mode"] = AuthEnums.DeploymentMode.SelfHostLite,
                    ["ConnectionStrings:SqliteConnection"] = $"Data Source={_databasePath}",
                    ["App:BaseUrl"] = "https://bot.example.com",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddSingleton<TimeProvider>(Clock);
        services.ConfigureHttpClientDefaults(client =>
            client.ConfigurePrimaryHttpMessageHandler(() => Providers.NewHandler())
        );
        services.AddSingleton(NewSocketFactory());
        services.AddSingleton(Substitute.For<ITwitchEventSubService>());
        services.AddSingleton(NewAppCredentials());
        services.AddDbContext<AppDbContext>(options => options.AddInterceptors(_ledger));
        overrides?.Invoke(services);
        _provider = services.BuildServiceProvider();
    }

    public static async Task<ChannelAccessHarness> StartAsync(
        Action<IServiceCollection>? overrides = null
    )
    {
        ChannelAccessHarness harness = new(overrides);
        await harness.InScopeAsync<AppDbContext>(database =>
            database.Database.EnsureCreatedAsync()
        );
        return harness;
    }

    public T Singleton<T>()
        where T : notnull => _provider.GetRequiredService<T>();

    /// <summary>Runs one step in its own scope, as one request does.</summary>
    public async Task<TResult> InScopeAsync<TService, TResult>(Func<TService, Task<TResult>> step)
        where TService : notnull
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task InScopeAsync<TService>(Func<TService, Task> step)
        where TService : notnull
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();
        await step(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<ChannelTokenRevocationDto> TakeBackAllAccessAsync(Guid channelId)
    {
        Result<ChannelTokenRevocationDto> result = await InScopeAsync<
            IChannelTokenRevocationService,
            Result<ChannelTokenRevocationDto>
        >(service => service.RevokeAllAsync(channelId));
        return Ok(result);
    }

    public Task<int> SupporterEventCountAsync(Guid channelId) =>
        InScopeAsync<IApplicationDbContext, int>(database =>
            database.SupporterEvents.CountAsync(recorded => recorded.BroadcasterId == channelId)
        );

    public static T Ok<T>(Result<T> result)
    {
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    // ─── Links of one channel ───────────────────────────────────────────────

    public async Task<Guid> AddChannelAsync(string name)
    {
        Guid channelId = Guid.CreateVersion7();
        User owner = new()
        {
            Id = Guid.CreateVersion7(),
            TwitchUserId = $"{name}-id",
            Username = name,
            UsernameNormalized = name,
            DisplayName = name,
        };
        await InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.Users.Add(owner);
            database.Channels.Add(
                new()
                {
                    Id = channelId,
                    OwnerUserId = owner.Id,
                    Name = name,
                    NameNormalized = name,
                    TwitchChannelId = owner.TwitchUserId,
                    ExternalChannelId = owner.TwitchUserId,
                    IsOnboarded = true,
                    BotChoice = AuthEnums.BotChoice.Shared,
                }
            );
            await database.SaveChangesAsync();
        });
        return channelId;
    }

    /// <summary>A YouTube channel of the same streamer, so it runs on the main channel's settings.</summary>
    public async Task<Guid> AddLinkedYouTubeAsync(Guid mainChannelId)
    {
        Guid channelId = Guid.CreateVersion7();
        await InScopeAsync<IApplicationDbContext>(async database =>
        {
            Guid ownerId = await database
                .Channels.Where(channel => channel.Id == mainChannelId)
                .Select(channel => channel.OwnerUserId)
                .SingleAsync();
            database.Channels.Add(
                new()
                {
                    Id = channelId,
                    OwnerUserId = ownerId,
                    Provider = AuthEnums.Platform.YouTube,
                    Name = "streamer on YouTube",
                    NameNormalized = "streamer on youtube",
                    ExternalChannelId = $"UC-{channelId:N}",
                    IsOnboarded = true,
                }
            );
            await database.SaveChangesAsync();
        });
        return channelId;
    }

    public Task<Guid> ConnectProviderAsync(
        Guid channelId,
        string provider,
        string? accountId = null
    ) =>
        InScopeAsync<IIntegrationTokenVault, Guid>(async vault =>
        {
            Result<IntegrationConnectionDto> connection = await vault.UpsertConnectionAsync(
                new(
                    channelId,
                    provider,
                    accountId ?? $"{provider}-{channelId:N}",
                    "streamer",
                    [],
                    null,
                    false,
                    null,
                    null
                )
            );
            Guid connectionId = Ok(connection).Id;
            Result stored = await vault.StoreTokensAsync(
                connectionId,
                new(
                    $"{provider}-access",
                    $"{provider}-refresh",
                    null,
                    Clock.GetUtcNow().UtcDateTime.AddHours(1)
                )
            );
            stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
            return connectionId;
        });

    public async Task AddOwnBotAsync(Guid channelId)
    {
        Guid connectionId = await ConnectProviderAsync(channelId, "twitch_bot");
        await InScopeAsync<IApplicationDbContext>(async database =>
        {
            BotAccount bot = new()
            {
                IdentityType = AuthEnums.BotIdentityType.Custom,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = $"bot-{channelId:N}",
                BotUsername = "own_bot",
                ConnectionId = connectionId,
                IsActive = true,
            };
            database.BotAccounts.Add(bot);
            database.ChannelBotAuthorizations.Add(
                new()
                {
                    BroadcasterId = channelId,
                    BotAccountId = bot.Id,
                    AuthorizedAt = Clock.GetUtcNow().UtcDateTime,
                    IsActive = true,
                }
            );
            await database.SaveChangesAsync();
        });
    }

    public async Task AddDiscordServerAsync(Guid channelId)
    {
        string guildId = $"guild-{channelId:N}";
        await ConnectProviderAsync(channelId, AuthEnums.IntegrationProvider.Discord, guildId);
        await InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.DiscordGuildConnections.Add(
                new() { BroadcasterId = channelId, GuildId = guildId }
            );
            await database.SaveChangesAsync();
        });
    }

    public Task ConnectObsAsync(Guid channelId) =>
        InScopeAsync<IObsConnectionService>(async obs =>
        {
            Ok(
                await obs.UpsertAsync(
                    channelId,
                    new()
                    {
                        Mode = "direct",
                        Port = ObsPort,
                        Password = "obs-password",
                        IsEnabled = true,
                    }
                )
            );
            Ok(await obs.GetBridgeSetupAsync(channelId, "https://bot.example.com"));
        });

    public Task ConnectVtsAsync(Guid channelId) =>
        InScopeAsync<IVtsConnectionService>(async vts =>
        {
            Ok(
                await vts.UpsertAsync(
                    channelId,
                    new()
                    {
                        Mode = "direct",
                        EventSubscriptionsMask = 0,
                        IsEnabled = true,
                    }
                )
            );
            Result stored = await vts.StorePluginTokenAsync(channelId, "plugin-token");
            stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
        });

    /// <summary>Connects a supporter source and returns the token of its inbound address, if it has one.</summary>
    public Task<string?> ConnectSupporterAsync(
        Guid channelId,
        string source,
        string mode,
        string secret
    ) =>
        InScopeAsync<ISupporterConnectionService, string?>(async supporters =>
        {
            SupporterConnectionDto connected = Ok(
                await supporters.UpsertAsync(
                    channelId,
                    Guid.Empty,
                    new(source, mode, secret, IntegrationConnectionId: null, IsEnabled: true)
                )
            );
            return connected.EndpointUrl?.Split('/')[^1];
        });

    public Task AddOutboundWebhookAsync(Guid channelId) =>
        InScopeAsync<IServiceProvider>(async services =>
        {
            IApplicationDbContext database = services.GetRequiredService<IApplicationDbContext>();
            database.HttpEgressAllowlists.Add(
                new()
                {
                    BroadcasterId = channelId,
                    Fqdn = OutboundHost,
                    IsEnabled = true,
                    MaxResponseBytes = 65536,
                }
            );
            await database.SaveChangesAsync();
            Ok(
                await services
                    .GetRequiredService<IOutboundWebhookEndpointService>()
                    .CreateAsync(
                        channelId,
                        Guid.Empty,
                        new()
                        {
                            Name = "outbound",
                            Fqdn = OutboundHost,
                            SubscribedEventTypes = ["*"],
                        }
                    )
            );
        });

    public async Task AddCustomFeedAsync(Guid channelId)
    {
        Guid ownerId = await OwnerIdAsync(channelId);
        await InScopeAsync<ICustomDataSourceService>(async feeds =>
            Ok(
                await feeds.CreateAsync(
                    channelId,
                    ownerId,
                    new(
                        "heart",
                        "Heart rate",
                        "poll",
                        PresetKey: null,
                        EndpointUrl: $"https://{OutboundHost}/heart",
                        AuthSecret: "feed-secret",
                        FieldMap: new Dictionary<string, string> { ["bpm"] = "$.bpm" },
                        PollIntervalSeconds: 60,
                        IsEnabled: true
                    )
                )
            )
        );
    }

    public Task AddInboundWebhookAsync(Guid channelId) =>
        InScopeAsync<IInboundWebhookEndpointService>(async endpoints =>
            Ok(
                await endpoints.CreateAsync(
                    channelId,
                    Guid.Empty,
                    new()
                    {
                        Name = "inbound",
                        Adapter = WebhookAdapterKind.Generic,
                        VerificationSecret = "inbound-secret",
                        GenericConfig = new(
                            "X-Signature",
                            null,
                            null,
                            "X-Timestamp",
                            null,
                            "$.type",
                            "$.id"
                        ),
                    }
                )
            )
        );

    public Task AddTtsKeysAsync(Guid channelId) =>
        InScopeAsync<ITtsConfigService>(async tts =>
        {
            Ok(
                await tts.SetByokKeyAsync(
                    channelId,
                    "azure",
                    new() { ApiKey = "azure-key", Region = "westeurope" }
                )
            );
            Ok(await tts.SetByokKeyAsync(channelId, "elevenlabs", new() { ApiKey = "eleven-key" }));
        });

    public Task AddOwnSpotifyAppAsync(Guid channelId) =>
        InScopeAsync<IChannelSpotifyCredentialsService>(async spotify =>
            Ok(await spotify.SetAsync(channelId, new("own-client-id", "own-client-secret")))
        );

    public Task AddLegacyServiceAsync(Guid channelId) =>
        InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.Services.Add(
                new()
                {
                    Name = "spotify",
                    BroadcasterId = channelId,
                    ClientId = "legacy-client-id",
                    ClientSecret = "legacy-client-secret",
                    AccessToken = "legacy-access",
                    RefreshToken = "legacy-refresh",
                    Enabled = true,
                }
            );
            await database.SaveChangesAsync();
        });

    private Task<Guid> OwnerIdAsync(Guid channelId) =>
        InScopeAsync<IApplicationDbContext, Guid>(database =>
            database
                .Channels.Where(channel => channel.Id == channelId)
                .Select(channel => channel.OwnerUserId)
                .SingleAsync()
        );

    public async Task AddAutomationKeyAsync(Guid channelId, string secret)
    {
        Guid ownerId = await OwnerIdAsync(channelId);
        await InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.AutomationApiTokens.Add(
                new()
                {
                    BroadcasterId = channelId,
                    Name = "stream-deck",
                    TokenHash = AutomationApiTokenService.HashSecret(secret),
                    TokenPrefix = secret[..6],
                    CreatedByUserId = ownerId,
                }
            );
            await database.SaveChangesAsync();
        });
    }

    // ─── Calls from outside ─────────────────────────────────────────────────

    /// <summary>A Patreon pledge signed with the right secret, posted at the channel's own address.</summary>
    public Task PostPatreonPledgeAsync(string token, string memberId)
    {
        byte[] body = Encoding.UTF8.GetBytes(
            $$$$"""{"data":{"type":"member","id":"{{{{memberId}}}}","attributes":{"currently_entitled_amount_cents":500,"full_name":"Pat"}}}"""
        );
        byte[] signature = HMACMD5.HashData(Encoding.UTF8.GetBytes(PatreonSecret), body);
        return PostAsync(
            token,
            body,
            new()
            {
                ["X-Patreon-Signature"] = Convert.ToHexStringLower(signature),
                ["X-Patreon-Event"] = "members:pledge:create",
            }
        );
    }

    /// <summary>A paid Shopify order signed with the right secret, posted at the channel's own address.</summary>
    public Task PostShopifyOrderAsync(string token, int orderId)
    {
        byte[] body = Encoding.UTF8.GetBytes(
            $$$"""{"id":{{{orderId}}},"total_price":"12.00","currency":"EUR","customer":{"first_name":"Sam","last_name":"Lee"}}"""
        );
        byte[] signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(ShopifySecret), body);
        return PostAsync(
            token,
            body,
            new()
            {
                ["X-Shopify-Hmac-SHA256"] = Convert.ToBase64String(signature),
                ["X-Shopify-Topic"] = "orders/paid",
            }
        );
    }

    /// <summary>One treat, handed over the way the Treatstream socket hands it over.</summary>
    public Task ReceiveTreatAsync(Guid channelId, string sentAt) =>
        InScopeAsync<ISupporterIngestService>(async ingest =>
        {
            Result received = await ingest.IngestAsync(
                channelId,
                "treatstream",
                $$"""{"sender":"Kim","receiver":"streamer","title":"Pizza","message":"enjoy","date_created":"{{sentAt}}"}"""
            );
            received.IsSuccess.Should().BeTrue(received.ErrorMessage);
        });

    private Task PostAsync(string token, byte[] body, Dictionary<string, string> headers) =>
        InScopeAsync<IInboundWebhookDispatcher>(dispatcher =>
            dispatcher.DispatchAsync(
                new()
                {
                    Token = token,
                    Method = "POST",
                    ContentType = "application/json",
                    Headers = headers,
                    RawBody = body,
                    ReceivedAtUtc = Clock.GetUtcNow().UtcDateTime,
                    RemoteIpHash = "sender",
                }
            )
        );

    // ─── The outside world ──────────────────────────────────────────────────

    private static IObsSocketFactory NewSocketFactory()
    {
        IObsSocketFactory factory = Substitute.For<IObsSocketFactory>();
        factory
            .ConnectAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                (call.Arg<Uri>().Port == ObsPort) switch
                {
                    true => NewObsSocket(),
                    false => NewVtsSocket(),
                }
            );
        return factory;
    }

    private static IObsSocket NewObsSocket()
    {
        DirectObsTransportTests.FakeObsSocket socket = new();
        DirectObsTransportTests.QueueHandshake(socket);
        return socket;
    }

    private static IObsSocket NewVtsSocket()
    {
        DirectObsTransportTests.FakeObsSocket socket = new();
        socket.BeforeSend = frame =>
        {
            using JsonDocument request = JsonDocument.Parse(frame);
            string? requestId = request.RootElement.GetProperty("requestID").GetString();
            socket.QueueIncoming(
                $$$"""{"apiName":"VTubeStudioPublicAPI","requestID":"{{{requestId}}}","messageType":"Response","data":{"authenticated":true}}"""
            );
            return Task.CompletedTask;
        };
        return socket;
    }

    private static ISystemCredentialsProvider NewAppCredentials()
    {
        ISystemCredentialsProvider credentials = Substitute.For<ISystemCredentialsProvider>();
        credentials
            .GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new SystemAppCredentials("app-id", "app-secret"));
        return credentials;
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await using (SqliteConnection connection = new($"Data Source={_databasePath}"))
            SqliteConnection.ClearPool(connection);
        try
        {
            File.Delete(_databasePath);
        }
        catch (IOException locked)
        {
            throw new InvalidOperationException(
                $"The database file is still in use, but {_ledger.Describe()}",
                locked
            );
        }
    }

    /// <summary>Answers every provider call: Kick refuses, everyone else says yes.</summary>
    internal sealed class ProviderEndpoints
    {
        public HttpMessageHandler NewHandler() => new Handler();

        private sealed class Handler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken
            )
            {
                bool refuses = request.RequestUri?.Host == "id.kick.com";
                HttpStatusCode status = refuses switch
                {
                    true => HttpStatusCode.BadRequest,
                    false => HttpStatusCode.OK,
                };
                return Task.FromResult(
                    new HttpResponseMessage(status) { Content = new StringContent("{}") }
                );
            }
        }
    }
}
