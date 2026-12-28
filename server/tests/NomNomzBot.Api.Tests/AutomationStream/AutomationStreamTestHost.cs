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

using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.AutomationStream;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.AutomationApi.Events;
using NomNomzBot.Infrastructure.AutomationApi.Stream;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NSubstitute;

namespace NomNomzBot.Api.Tests.AutomationStream;

/// <summary>
/// The automation API as a client meets it: the real stream endpoint and REST controller, the real key
/// service, authenticator, command service and event bus, over SQLite and a fake clock. Substitutes stand
/// only for the outside world (chat, music, OBS) and for the run of the invoked target.
/// </summary>
internal sealed class AutomationStreamTestHost : IAsyncDisposable
{
    public static readonly Guid Owner = Guid.Parse("0192c000-0000-7000-8000-000000000001");
    public static readonly Guid Channel = Guid.Parse("0192c000-0000-7000-8000-000000000002");
    public static readonly Guid PipelineId = Guid.Parse("0192c000-0000-7000-8000-000000000003");

    private readonly ActAsTestHost _host;

    private AutomationStreamTestHost(
        ActAsTestHost host,
        FakeTimeProvider clock,
        TaskCompletionSource<InvocationContext> invoked
    )
    {
        _host = host;
        Clock = clock;
        Invoked = invoked;
    }

    public FakeTimeProvider Clock { get; }

    /// <summary>The context of the first target run an invoke started.</summary>
    public TaskCompletionSource<InvocationContext> Invoked { get; }

    public HttpClient Client => _host.Client;

    public static async Task<AutomationStreamTestHost> StartAsync()
    {
        FakeTimeProvider clock = new(new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        TaskCompletionSource<InvocationContext> invoked = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        ActAsTestHost host = await ActAsTestHost.StartAsync(
            Owner,
            services => Register(services, clock, invoked),
            app =>
            {
                app.UseRateLimiter();
                app.UseWebSockets();
            },
            endpoints => endpoints.MapAutomationStream()
        );
        await host.SeedAsync(Seed);

        return new(host, clock, invoked);
    }

    public async Task<IssuedAutomationTokenDto> CreateKeyAsync(DateTime? expiresAt = null)
    {
        Result<IssuedAutomationTokenDto> issued = await WithKeysAsync(keys =>
            keys.CreateAsync(
                Channel,
                Owner,
                new()
                {
                    Name = $"key-{Guid.CreateVersion7():N}",
                    Scopes = ["invoke", "read", "events", "chat"],
                    ExpiresAt = expiresAt,
                }
            )
        );
        return issued.Value;
    }

    public async Task<T> WithKeysAsync<T>(Func<IAutomationApiTokenService, Task<T>> use)
    {
        await using AsyncServiceScope scope = _host.Server.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<IAutomationApiTokenService>());
    }

    /// <summary>Changes the key's row only, the way another process of the bot would: no event reaches this one.</summary>
    public Task RevokeElsewhereAsync(Guid tokenId) =>
        _host.SeedAsync(async db =>
        {
            AutomationApiToken token =
                await db.AutomationApiTokens.FindAsync(tokenId)
                ?? throw new InvalidOperationException("The key is not stored.");
            token.RevokedAt = Clock.GetUtcNow().UtcDateTime;
        });

    public Task PublishOnlineAsync() =>
        _host
            .Server.Services.GetRequiredService<IEventBus>()
            .PublishAsync(
                new ChannelOnlineEvent
                {
                    BroadcasterId = Channel,
                    Provider = "twitch",
                    BroadcasterDisplayName = "Stoney_Eagle",
                    StreamTitle = "Testing",
                    GameName = "Science",
                    StartedAt = Clock.GetUtcNow(),
                }
            );

    public Task<AutomationStreamTestClient> ConnectAsync() =>
        AutomationStreamTestClient.ConnectAsync(_host.Server);

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? secret,
        HttpContent? body = null
    )
    {
        using HttpRequestMessage request = new(method, path) { Content = body };
        if (secret is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return await Client.SendAsync(request);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static AutomationEventRegistry Registry() => new([new StreamOnlineEventDescriptor()]);

    private static void Register(
        IServiceCollection services,
        FakeTimeProvider clock,
        TaskCompletionSource<InvocationContext> invoked
    )
    {
        services.AddSingleton<TimeProvider>(clock);
        services.AddRateLimiter(options => options.AddNomNomzRateLimitPolicies());

        services.AddSingleton<EventLogger>();
        services.AddSingleton(Substitute.For<IChannelOnboardingGate>());
        services.AddSingleton<DetachedWork>();
        services.AddSingleton<IEventBus, EventBus>();
        services.AddSingleton<IAutomationEventRegistry>(Registry());
        services.AddScoped<
            IEventHandler<ChannelOnlineEvent>,
            AutomationEventBridgeHandler<ChannelOnlineEvent>
        >();
        AddStreamHandlers(services);

        services.AddSingleton<IAutomationSessionRegistry, AutomationSessionRegistry>();
        services.AddSingleton<AutomationStreamCoordinator>();
        services.AddScoped<IAutomationTokenAuthenticator, AutomationTokenAuthenticator>();
        services.AddScoped<AutomationStepAccess>();
        services.AddScoped<IAutomationApiTokenService, AutomationApiTokenService>();
        services.AddScoped<IAutomationCommandService, AutomationCommandService>();
        services.AddScoped<IPipelineOptionRegistry, PipelineOptionRegistry>();
        services.AddSingleton(Substitute.For<IAutomationPairingService>());
        services.AddSingleton(Substitute.For<IAutomationHistoryService>());

        IDeploymentProfileService profile = Substitute.For<IDeploymentProfileService>();
        profile.Current.Returns(
            new DeploymentProfileSnapshot(
                Guid.CreateVersion7(),
                DeploymentMode.SelfHostLite,
                WasAutoDetected: false,
                default,
                default,
                default,
                default,
                default,
                default,
                RlsEnabled: false,
                default
            )
        );
        services.AddSingleton(profile);

        IRateLimiterPartitionStore limiter = Substitute.For<IRateLimiterPartitionStore>();
        limiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(true, 10, TimeSpan.Zero));
        services.AddSingleton(limiter);
        services.AddSingleton(Substitute.For<ITwitchWhispersApi>());
        services.AddSingleton(Substitute.For<IChannelTwitchBotResolver>());
        services.AddSingleton(Substitute.For<IMusicService>());
        services.AddSingleton(Substitute.For<IMusicProviderManageApi>());
        services.AddSingleton(Substitute.For<IObsControlService>());

        ICommandInvoker invoker = Substitute.For<ICommandInvoker>();
        invoker
            .InvokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<BindingTarget>(),
                Arg.Any<InvocationContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                invoked.TrySetResult(call.ArgAt<InvocationContext>(2));
                return Result.Success(new InvocationOutcome(true, null, null));
            });
        services.AddSingleton(invoker);
    }

    // Every bus handler that lives beside the stream, found the way the deployed API finds them.
    private static void AddStreamHandlers(IServiceCollection services)
    {
        IEnumerable<Type> handlers = typeof(AutomationStreamCoordinator)
            .Assembly.GetTypes()
            .Where(type =>
                type is { IsAbstract: false, IsGenericTypeDefinition: false }
                && type.Namespace == typeof(AutomationStreamCoordinator).Namespace
            );

        foreach (Type handler in handlers)
        {
            foreach (
                Type contract in handler
                    .GetInterfaces()
                    .Where(contract =>
                        contract.IsGenericType
                        && contract.GetGenericTypeDefinition() == typeof(IEventHandler<>)
                    )
            )
                services.AddScoped(contract, handler);
        }
    }

    private static Task Seed(AppDbContext db)
    {
        db.Users.Add(
            new()
            {
                Id = Owner,
                TwitchUserId = "1000001",
                Username = "Stoney_Eagle",
                UsernameNormalized = "stoney_eagle",
                DisplayName = "Stoney_Eagle",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Owner,
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
                TwitchChannelId = "1000001",
                ExternalChannelId = "1000001",
                IsOnboarded = true,
            }
        );
        db.Pipelines.Add(
            new Pipeline
            {
                Id = PipelineId,
                BroadcasterId = Channel,
                Name = "greet",
            }
        );
        return Task.CompletedTask;
    }
}
