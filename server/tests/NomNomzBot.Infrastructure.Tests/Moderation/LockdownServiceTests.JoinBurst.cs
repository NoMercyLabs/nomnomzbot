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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.ChatSafety;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Moderation.Lockdown;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// A wave of new chatters on the live chat path: real handler, real evaluation, real lockdown, against the
/// same stateful fake of the room as the other lockdown tests.
/// </summary>
public partial class LockdownServiceTests
{
    private readonly IInboundOriginModerator _origin = Substitute.For<IInboundOriginModerator>();
    private readonly IModerationService _accounts = Substitute.For<IModerationService>();

    /// <summary>The channel's own saved choice; watch-only off is its yes to automatic action.</summary>
    private void SaveChannel(bool watchOnly)
    {
        using AppDbContext db = NewDbContext();
        db.Channels.Add(
            new Channel
            {
                Id = Channel,
                OwnerUserId = Guid.CreateVersion7(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "chan-ext",
                IsOnboarded = true,
                Name = "chan",
                NameNormalized = "chan",
            }
        );
        db.SpamDefensePolicies.Add(
            new SpamDefensePolicy
            {
                BroadcasterId = Channel,
                IsEnabled = true,
                DryRun = watchOnly,
                EnforcementEligibleAt = T0.UtcDateTime.AddDays(-1),
            }
        );
        db.SaveChanges();
    }

    private ServiceProvider NewChatPath()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IEventBus>(_bus);
        services.AddSingleton<ICacheService>(_cache);
        services.AddSingleton(_chat);
        services.AddSingleton(_moderation);
        services.AddSingleton(_origin);
        services.AddSingleton(_accounts);
        services.AddSingleton(ViolationEscalationDoubles.NotHandled());
        services.AddSingleton(Substitute.For<IModeratorChatReaders>());
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<ChatSafetyMeter>();
        services.AddSingleton<ChatterJoinBurstTracker>();
        services.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions()));
        services.AddScoped(_ => NewDbContext());
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
        services.AddScoped<ISpamDefenseService>(sp =>
        {
            IApplicationDbContext db = sp.GetRequiredService<IApplicationDbContext>();
            return new SpamDefenseService(
                db,
                _time,
                _accounts,
                new CurrentTenantService(),
                Substitute.For<ITwitchUsersApi>(),
                Substitute.For<IFollowStateService>(),
                new StaffMessageEchoes(db, _time),
                new OperatorModeratedSenders(
                    db,
                    SpamDefenseServiceTests.NoModeratedChannels(),
                    sp.GetRequiredService<IMemoryCache>()
                ),
                sp.GetRequiredService<IActingModeratorResolverService>(),
                sp.GetRequiredService<OwnBanUndo>(),
                sp.GetRequiredService<ChatterJoinBurstTracker>()
            );
        });
        services.AddOwnBanUndo();
        services.AddScoped<SpamCampaignReversalExecutor>();
        services.AddScoped<SpamEnforcementExecutor>();
        services.AddScoped<SpamCorrelationService>();
        services.AddScoped<IPlatformLockdownAdapter, TwitchLockdownAdapter>();
        services.AddScoped<ILockdownService, LockdownService>();
        services.AddScoped<JoinBurstLockdown>();
        return services.BuildServiceProvider();
    }

    private async Task NewChatterAsync(ServiceProvider chatPath, string userId)
    {
        SpamDefenseHandler handler = new(
            new SpamDefenseRunner(
                chatPath.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<SpamDefenseRunner>.Instance
            )
        );
        await handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Channel,
                Provider = AuthEnums.Platform.Twitch,
                TwitchBroadcasterId = "chan-ext",
                MessageId = $"m-{userId}",
                UserId = userId,
                UserLogin = userId,
                UserDisplayName = userId,
                // Shorter than the shortest text that is compared, so the wave is no spam campaign.
                Message = "hello",
                Fragments = [],
                Badges = [],
                IsBroadcaster = false,
                IsModerator = false,
                IsVip = false,
                IsSubscriber = false,
            },
            CancellationToken.None
        );
    }

    /// <summary>One new chatter a minute for twelve minutes, then six in one minute.</summary>
    private async Task WaveAsync(ServiceProvider chatPath)
    {
        for (int minute = 0; minute < 12; minute++)
        {
            await NewChatterAsync(chatPath, $"calm{minute}");
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        for (int i = 0; i < 6; i++)
            await NewChatterAsync(chatPath, $"wave{i}");
    }

    [Fact]
    public async Task A_join_burst_starts_one_lockdown_that_the_restore_worker_ends_and_nobody_is_acted_on()
    {
        SaveChannel(watchOnly: false);
        await using ServiceProvider chatPath = NewChatPath();

        await WaveAsync(chatPath);

        LockdownWindowRecord window = Windows().Should().ContainSingle().Subject;
        window.Trigger.Should().Be(JoinBurstLockdown.Trigger);
        _shieldOn.Should().BeTrue();
        _room.FollowerMode.Should().BeTrue();
        _room.SlowMode.Should().BeTrue();
        _room.UniqueChatMode.Should().BeTrue();

        _time.Advance(TimeSpan.FromMinutes(16));
        (LockdownExpiryWorker worker, TickSignalGuard guard) = NewExpiryWorker();
        await StartAsync(worker, guard);
        await worker.StopAsync(CancellationToken.None);

        Windows().Single().RestoredAt.Should().NotBeNull();
        _shieldOn.Should().BeFalse();
        _room.Should().Be(NewRoom());
        AssertNoActionAgainstAPerson();
        _accounts
            .ReceivedCalls()
            .Select(call => call.GetMethodInfo().Name)
            .Should()
            .NotContain([
                nameof(IModerationService.BanAsync),
                nameof(IModerationService.TimeoutAsync),
            ]);
        _origin.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_channel_in_watch_only_never_gets_an_automatic_lockdown()
    {
        SaveChannel(watchOnly: true);
        await using ServiceProvider chatPath = NewChatPath();

        await WaveAsync(chatPath);

        Windows().Should().BeEmpty();
        _shieldOn.Should().BeFalse();
    }

    [Fact]
    public async Task A_raid_reported_after_its_first_viewers_ends_the_lockdown_they_set_off()
    {
        SaveChannel(watchOnly: false);
        await using ServiceProvider chatPath = NewChatPath();
        await WaveAsync(chatPath);

        await new RaidLiftsJoinBurstLockdownHandler(
            chatPath.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<RaidLiftsJoinBurstLockdownHandler>.Instance
        ).HandleAsync(
            new RaidEvent
            {
                BroadcasterId = Channel,
                FromUserId = "900",
                FromDisplayName = "Friend",
                FromLogin = "friend",
                ViewerCount = 40,
            },
            CancellationToken.None
        );

        Windows().Single().RestoredAt.Should().NotBeNull();
        _room.Should().Be(NewRoom());

        _time.Advance(TimeSpan.FromMinutes(1));
        for (int i = 0; i < 6; i++)
            await NewChatterAsync(chatPath, $"raider{i}");

        Windows().Should().ContainSingle("the bot keeps its hands off after a lockdown was ended");
    }
}
