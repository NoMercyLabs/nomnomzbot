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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The shared settings cost nothing extra per chat message: with both channels loaded in memory, a message in
/// the linked YouTube chat reads the database as often as one in the Twitch chat.
/// </summary>
public sealed class LinkedChatDatabaseReadTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();
    private readonly DatabaseReadCounter _counter = new();
    private readonly IChannelRegistry _registry = Substitute.For<IChannelRegistry>();
    private readonly MemoryCache _moderatedCache = new(new MemoryCacheOptions());

    public LinkedChatDatabaseReadTests()
    {
        Load(LinkedChannelsDatabase.Twitch);
        Load(LinkedChannelsDatabase.YouTube);
    }

    public void Dispose()
    {
        _moderatedCache.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task A_message_is_checked_against_the_filters_with_one_read_in_each_chat()
    {
        (await FilterReadsAsync(LinkedChannelsDatabase.Twitch)).Should().Be(1);
        (await FilterReadsAsync(LinkedChannelsDatabase.YouTube)).Should().Be(1);
    }

    [Fact]
    public async Task The_spam_settings_cost_the_linked_chat_no_extra_read()
    {
        int twitch = await SpamSettingsReadsAsync(LinkedChannelsDatabase.Twitch);

        twitch.Should().BePositive();
        (await SpamSettingsReadsAsync(LinkedChannelsDatabase.YouTube)).Should().Be(twitch);
    }

    [Fact]
    public async Task The_rules_of_a_linked_chat_are_read_once_and_then_come_from_memory()
    {
        await using AppDbContext db = _database.NewContext(_counter);
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        await using ServiceProvider provider = services.BuildServiceProvider();
        AutoModRuleCache cache = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<AutoModRuleCache>.Instance
        );
        await cache.GetAsync(LinkedChannelsDatabase.YouTube, CancellationToken.None);
        _counter.Reads.Should().BePositive();
        _counter.Reads = 0;

        await cache.GetAsync(LinkedChannelsDatabase.YouTube, CancellationToken.None);

        _counter.Reads.Should().Be(0);
    }

    private void Load(Guid channelId) =>
        _registry
            .Get(channelId)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = channelId,
                    ConfigBroadcasterId = LinkedChannelsDatabase.Twitch,
                    TwitchChannelId = "chan-ext",
                    ChannelName = "chan",
                }
            );

    private async Task<int> FilterReadsAsync(Guid channelId)
    {
        await using AppDbContext db = _database.NewContext(_counter);
        ChatFilterExecutionHandler handler = new(
            db,
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<IInboundOriginModerator>(),
            Substitute.For<IModerationEscalationService>(),
            Substitute.For<IModerationQueueService>(),
            Substitute.For<IUserService>(),
            TestSanction.Held(),
            Substitute.For<IEventBus>(),
            Substitute.For<ICommandInvoker>(),
            NullLogger<ChatFilterExecutionHandler>.Instance,
            _registry
        );
        _counter.Reads = 0;

        await handler.HandleAsync(
            new()
            {
                MessageId = "msg-1",
                BroadcasterId = channelId,
                TwitchBroadcasterId = "chan-ext",
                Provider = AuthEnums.Platform.Twitch,
                UserId = "viewer-1",
                UserDisplayName = "Viewer",
                UserLogin = "viewer",
                Message = "hello there",
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            }
        );
        return _counter.Reads;
    }

    private async Task<int> SpamSettingsReadsAsync(Guid channelId)
    {
        await using AppDbContext db = _database.NewContext(_counter);
        SpamDefenseService service = new(
            db,
            TimeProvider.System,
            Substitute.For<IModerationService>(),
            new CurrentTenantService(),
            Substitute.For<ITwitchUsersApi>(),
            Substitute.For<IFollowStateService>(),
            new(db, TimeProvider.System),
            new(db, SpamDefenseServiceTests.NoModeratedChannels(), _moderatedCache),
            Substitute.For<IActingModeratorResolverService>(),
            OwnBanUndoBuilder.Over(db),
            channels: _registry
        );
        _counter.Reads = 0;

        await service.GetSettingsAsync(channelId);
        return _counter.Reads;
    }
}
