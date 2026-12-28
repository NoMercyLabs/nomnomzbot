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
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Assets.Services;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NSubstitute;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// The real request path with one streamer who has a Twitch, a Kick and a YouTube channel, a streamer with
/// only a Kick channel, and a stranger. The helpers hold their right on one side of the link only.
/// </summary>
internal sealed class StreamerSettingsHost : IAsyncDisposable
{
    public const string MainName = "main_streamer";

    public static readonly Guid Owner = Guid.Parse("0192b000-0000-7000-8000-000000001701");
    public static readonly Guid LinkedHelper = Guid.Parse("0192b000-0000-7000-8000-000000001702");
    public static readonly Guid MainHelper = Guid.Parse("0192b000-0000-7000-8000-000000001703");
    public static readonly Guid Stranger = Guid.Parse("0192b000-0000-7000-8000-000000001704");
    public static readonly Guid Solo = Guid.Parse("0192b000-0000-7000-8000-000000001705");

    public static readonly Guid Main = Guid.Parse("0192b000-0000-7000-8000-000000001711");
    public static readonly Guid Kick = Guid.Parse("0192b000-0000-7000-8000-000000001712");
    public static readonly Guid YouTube = Guid.Parse("0192b000-0000-7000-8000-000000001713");
    public static readonly Guid StrangerMain = Guid.Parse("0192b000-0000-7000-8000-000000001714");
    public static readonly Guid SoloKick = Guid.Parse("0192b000-0000-7000-8000-000000001715");

    private readonly ActAsTestHost _host;

    private StreamerSettingsHost(ActAsTestHost host) => _host = host;

    public static async Task<StreamerSettingsHost> StartAsync(
        Action<IServiceCollection>? alsoRegister = null
    )
    {
        ActAsTestHost host = await ActAsTestHost.StartAsync(
            Guid.Empty,
            services =>
            {
                RegisterModeration(services);
                alsoRegister?.Invoke(services);
            }
        );
        await host.SeedAsync(SeedAsync);
        return new(host);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    public async Task<HttpResponseMessage> SendAsync(
        Guid caller,
        Guid channelId,
        HttpMethod method,
        string path,
        object? body = null,
        Guid? loginChannelId = null
    )
    {
        string token = (await _host.LoginAsync(caller, loginChannelId ?? channelId)).AccessToken;
        // A path from the root names no channel: the dashboard sends the selected one in a header.
        bool fromRoot = path.StartsWith('/');
        string url = fromRoot switch
        {
            true => path,
            false => $"/api/v1/channels/{channelId}/{path}",
        };
        using HttpRequestMessage request = new(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (fromRoot)
            request.Headers.Add("X-Channel-Id", channelId.ToString());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await _host.Client.SendAsync(request);
    }

    public Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> read) => _host.ReadAsync(read);

    public Task ChangeAsync(Func<AppDbContext, Task> change) => _host.SeedAsync(change);

    /// <summary>Asks the bot's own reader of the setting whether the saved value applies in this chat.</summary>
    public async Task<bool> BotAppliesAsync(SafetySetting setting, Guid channelId)
    {
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        return await setting.BotApplies(scope.ServiceProvider, channelId);
    }

    /// <summary>The change events of the saves so far.</summary>
    public List<ChannelConfigChangedEvent> ConfigChanges() =>
        [
            .. _host
                .EventBus.ReceivedCalls()
                .SelectMany(call => call.GetArguments())
                .OfType<ChannelConfigChangedEvent>(),
        ];

    /// <summary>Hands the published change events to the bot's cache handler, as the event bus does.</summary>
    public async Task DeliverConfigChangesAsync()
    {
        AutoModRuleCacheInvalidator invalidator = new(
            _host.Services.GetRequiredService<IAutoModRuleCache>()
        );
        foreach (ChannelConfigChangedEvent change in ConfigChanges())
            await invalidator.HandleAsync(change, CancellationToken.None);
    }

    private static void RegisterModeration(IServiceCollection services)
    {
        services.AddScoped<IModerationService, ModerationService>();
        services.AddScoped<IModerationHistoryService, ModerationHistoryService>();
        services.AddScoped<IModerationEscalationService, ModerationEscalationService>();
        services.AddScoped<IChatFilterService, ChatFilterService>();
        services.AddScoped<ISpamDefenseService, SpamDefenseService>();
        services.AddScoped<OwnBanUndo>();
        services.AddScoped<StandingRestriction>();
        services.AddScoped<MassBanChannelPlanner>();
        services.AddScoped<MassBanLiveChannels>();
        services.AddSingleton(Substitute.For<ITwitchTokenResolver>());
        services.AddScoped<ViewerContentPurgeSettings>();
        services.AddScoped<StaffMessageEchoes>();
        services.AddScoped<OperatorModeratedSenders>();
        services.AddSingleton<IAutoModRuleCache, AutoModRuleCache>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITenantSequenceAllocator, TenantSequenceAllocator>();
        services.AddSingleton<ICooldownManager, CooldownManager>();
        services.AddSingleton(Substitute.For<IChannelAssetStore>());
        services.AddSingleton(Substitute.For<IPipelineStepReferenceScanner>());
        services.AddSingleton<IVoiceListenerPresence, VoiceListenerPresence>();

        // The platforms accept every message the bot removes.
        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();
        twitch
            .DeleteChatMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        services.AddSingleton(twitch);
        IInboundOriginModerator linkedPlatforms = Substitute.For<IInboundOriginModerator>();
        linkedPlatforms
            .DeleteMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InboundModerationOutcome.Done());
        services.AddSingleton(linkedPlatforms);
        // Nobody knows the viewer of the sample line yet.
        IUserIdentityService identities = Substitute.For<IUserIdentityService>();
        identities
            .ResolveUserAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Errors.NotFound<Guid>("User", "viewer-1"));
        services.AddSingleton(identities);

        services.AddSingleton(Substitute.For<IOperatorModeratedChannelResolver>());
        services.AddSingleton(Substitute.For<IActingModeratorResolverService>());
        services.AddSingleton(Substitute.For<ILockdownService>());
        services.AddSingleton(Substitute.For<IOperatorNetworkBanService>());
        services.AddSingleton(Substitute.For<IViewerReportService>());
        services.AddSingleton(Substitute.For<IModerationQueueService>());
        services.AddSingleton(Substitute.For<ISharedBanService>());
        services.AddSingleton(Substitute.For<INetworkNukeService>());
        services.AddSingleton(Substitute.For<IMassBanConsentService>());
        services.AddSingleton(Substitute.For<ITwitchChatApi>());
        services.AddSingleton(Substitute.For<ITwitchUsersApi>());
        services.AddSingleton(Substitute.For<IShoutoutQueue>());
        services.AddSingleton(Substitute.For<ITemplateHelperValidator>());
        services.AddSingleton(Substitute.For<IShoutoutSuggestionService>());
        services.AddSingleton(Substitute.For<IChannelPlatformModerator>());
        services.AddSingleton(Substitute.For<ILowTrustStatusService>());
        services.AddSingleton(Substitute.For<IFollowStateService>());
        services.AddSingleton(Substitute.For<ICommandInvoker>());
    }

    private static async Task SeedAsync(AppDbContext db)
    {
        db.Users.AddRange(
            User(Owner, MainName),
            User(LinkedHelper, "linked_helper"),
            User(MainHelper, "main_helper"),
            User(Stranger, "stranger"),
            User(Solo, "solo")
        );
        db.Channels.AddRange(
            Channel(Main, Owner, MainName, AuthEnums.Platform.Twitch),
            Channel(Kick, Owner, "main_on_kick", AuthEnums.Platform.Kick),
            Channel(YouTube, Owner, "main_on_youtube", AuthEnums.Platform.YouTube),
            Channel(StrangerMain, Stranger, "stranger", AuthEnums.Platform.Twitch),
            Channel(SoloKick, Solo, "solo", AuthEnums.Platform.Kick)
        );
        AddHelper(db, LinkedHelper, Kick);
        AddHelper(db, LinkedHelper, YouTube);
        AddHelper(db, MainHelper, Main);
        await new ActionDefinitionSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        Guid spamPolicy = await db
            .ActionDefinitions.Where(action => action.ActionKey == "spam:policy:manage")
            .Select(action => action.Id)
            .SingleAsync();
        db.PermitGrants.AddRange(
            Grant(LinkedHelper, Kick, spamPolicy),
            Grant(LinkedHelper, YouTube, spamPolicy),
            Grant(MainHelper, Main, spamPolicy)
        );
    }

    // Only the streamer changes the spam protection, unless they hand that one right to a person.
    private static PermitGrant Grant(Guid userId, Guid channelId, Guid actionId) =>
        new()
        {
            BroadcasterId = channelId,
            UserId = userId,
            GrantType = PermitGrantType.Capability,
            ActionDefinitionId = actionId,
            GrantedByUserId = Owner,
        };

    // The highest helper role, so a refusal is about the channel and never about the level.
    private static void AddHelper(AppDbContext db, Guid userId, Guid channelId)
    {
        DateTime now = DateTime.UtcNow;
        db.ChannelModerators.Add(
            new()
            {
                ChannelId = channelId,
                UserId = userId,
                GrantedAt = now,
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = channelId,
                UserId = userId,
                ManagementRole = ManagementRole.Broadcaster,
                LevelValue = PermissionLevel.Broadcaster.ToLevelValue(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = now,
            }
        );
    }

    private static Channel Channel(Guid id, Guid owner, string name, string provider) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Name = name,
            NameNormalized = name,
            Provider = provider,
            TwitchChannelId = (provider == AuthEnums.Platform.Twitch) switch
            {
                true => id.ToString("N")[^10..],
                false => null,
            },
            ExternalChannelId = id.ToString("N")[^12..],
            IsOnboarded = true,
        };

    private static User User(Guid id, string username) =>
        new()
        {
            Id = id,
            TwitchUserId = id.ToString("N")[^10..],
            Username = username,
            UsernameNormalized = username,
            DisplayName = username,
            Color = "#1E90FF",
        };
}
