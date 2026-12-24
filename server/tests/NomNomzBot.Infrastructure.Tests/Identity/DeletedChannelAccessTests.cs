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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Tests.Integrations;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The delete dialog promises that the accounts of the channel are disconnected and its events removed. Runs the
/// production registrations: only the outside world is faked, and Kick refuses every call to end the access.
/// </summary>
public sealed class DeletedChannelAccessTests
{
    [Fact]
    public async Task Delete_leaves_no_usable_token_of_the_channel_and_unsubscribes_while_it_still_can()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid channelId = await harness.AddChannelAsync("streamer");
        Guid twitch = await harness.ConnectProviderAsync(channelId, "twitch");
        Guid spotify = await harness.ConnectProviderAsync(channelId, "spotify");
        bool tokenReadableAtUnsubscribe = false;
        ITwitchEventSubService eventSub = harness.Singleton<ITwitchEventSubService>();
        eventSub
            .UnsubscribeAllAsync(channelId, Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                tokenReadableAtUnsubscribe = await IsUsableAsync(harness, twitch);
                return Result.Success();
            });

        await DeleteAsync(harness, channelId);

        await eventSub.Received(1).UnsubscribeAllAsync(channelId, Arg.Any<CancellationToken>());
        tokenReadableAtUnsubscribe
            .Should()
            .BeTrue("Twitch only removes subscriptions for a live token");
        (await IsUsableAsync(harness, twitch)).Should().BeFalse();
        (await IsUsableAsync(harness, spotify)).Should().BeFalse();
        (await ReadChannelAsync(harness, channelId)).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Delete_leaves_the_owners_other_channel_and_the_shared_bot_connected()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid channelId = await harness.AddChannelAsync("streamer");
        Guid otherId = await harness.AddChannelAsync("second");
        await GiveSameOwnerAsync(harness, channelId, otherId);
        Guid own = await harness.ConnectProviderAsync(channelId, "spotify");
        Guid other = await harness.ConnectProviderAsync(otherId, "spotify");
        (Guid sharedBot, Guid sharedConnection) = await AddSharedBotAsync(harness, channelId);

        await DeleteAsync(harness, channelId);

        (await IsUsableAsync(harness, own)).Should().BeFalse();
        (await IsUsableAsync(harness, other)).Should().BeTrue();
        (await IsUsableAsync(harness, sharedConnection)).Should().BeTrue();
        BotAccount bot = await harness.InScopeAsync<IApplicationDbContext, BotAccount>(database =>
            database.BotAccounts.IgnoreQueryFilters().SingleAsync(row => row.Id == sharedBot)
        );
        bot.IsActive.Should().BeTrue();
        bot.DeletedAt.Should().BeNull();
        (await ReadChannelAsync(harness, otherId)).DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Delete_finishes_and_drops_our_token_when_the_provider_refuses_the_revoke()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid channelId = await harness.AddChannelAsync("streamer");
        Guid kick = await harness.ConnectProviderAsync(channelId, "kick");

        await DeleteAsync(harness, channelId);

        (await IsUsableAsync(harness, kick)).Should().BeFalse();
        (await ReadChannelAsync(harness, channelId)).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Delete_finishes_when_the_event_unsubscribe_throws()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid channelId = await harness.AddChannelAsync("streamer");
        Guid twitch = await harness.ConnectProviderAsync(channelId, "twitch");
        ITwitchEventSubService eventSub = harness.Singleton<ITwitchEventSubService>();
        eventSub
            .UnsubscribeAllAsync(channelId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("twitch is down"));

        await DeleteAsync(harness, channelId);

        await eventSub.Received(1).UnsubscribeAllAsync(channelId, Arg.Any<CancellationToken>());
        (await IsUsableAsync(harness, twitch)).Should().BeFalse();
        (await ReadChannelAsync(harness, channelId)).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Restore_names_the_accounts_the_delete_disconnected_except_one_connected_since()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid channelId = await harness.AddChannelAsync("streamer");
        await harness.ConnectProviderAsync(channelId, "twitch");
        await harness.ConnectProviderAsync(channelId, "spotify");
        await DeleteAsync(harness, channelId);
        await harness.ConnectProviderAsync(channelId, "twitch");
        Guid owner = (await ReadChannelAsync(harness, channelId)).OwnerUserId;

        Result<ChannelRestoredDto> restored = await harness.InScopeAsync<
            IChannelService,
            Result<ChannelRestoredDto>
        >(channels => channels.RestoreAsync(channelId.ToString(), owner));

        restored.IsSuccess.Should().BeTrue(restored.ErrorMessage);
        restored.Value.AccountsToReconnect.Should().Equal("spotify");
        (await ReadChannelAsync(harness, channelId)).DeletedAt.Should().BeNull();
    }

    private static async Task DeleteAsync(ChannelAccessHarness harness, Guid channelId)
    {
        Result deleted = await harness.InScopeAsync<IChannelService, Result>(channels =>
            channels.DeleteAsync(channelId.ToString())
        );
        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
    }

    private static async Task<bool> IsUsableAsync(ChannelAccessHarness harness, Guid connectionId)
    {
        Result<DecryptedTokenDto> token = await harness.InScopeAsync<
            IIntegrationTokenVault,
            Result<DecryptedTokenDto>
        >(vault => vault.GetAccessTokenAsync(connectionId));
        return token.IsSuccess;
    }

    private static Task<Channel> ReadChannelAsync(ChannelAccessHarness harness, Guid channelId) =>
        harness.InScopeAsync<IApplicationDbContext, Channel>(database =>
            database.Channels.IgnoreQueryFilters().SingleAsync(row => row.Id == channelId)
        );

    private static Task GiveSameOwnerAsync(
        ChannelAccessHarness harness,
        Guid channelId,
        Guid otherId
    ) =>
        harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            Channel first = await database.Channels.SingleAsync(row => row.Id == channelId);
            Channel second = await database.Channels.SingleAsync(row => row.Id == otherId);
            second.OwnerUserId = first.OwnerUserId;
            await database.SaveChangesAsync();
        });

    /// <summary>The platform's own bot: its connection belongs to no channel, this channel only uses it.</summary>
    private static async Task<(Guid BotId, Guid ConnectionId)> AddSharedBotAsync(
        ChannelAccessHarness harness,
        Guid channelId
    )
    {
        DateTime now = harness.Clock.GetUtcNow().UtcDateTime;
        Guid connectionId = await harness.InScopeAsync<IIntegrationTokenVault, Guid>(async vault =>
        {
            Result<IntegrationConnectionDto> connection = await vault.UpsertConnectionAsync(
                new(null, "twitch_bot", "shared-bot-id", "nomnomzbot", [], null, false, null, null)
            );
            Guid id = ChannelAccessHarness.Ok(connection).Id;
            Result stored = await vault.StoreTokensAsync(
                id,
                new("shared-access", "shared-refresh", null, now.AddHours(1))
            );
            stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
            return id;
        });
        BotAccount bot = new()
        {
            IdentityType = AuthEnums.BotIdentityType.Shared,
            Platform = AuthEnums.Platform.Twitch,
            BotUserId = "shared-bot-id",
            BotUsername = "nomnomzbot",
            ConnectionId = connectionId,
            IsActive = true,
        };
        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.BotAccounts.Add(bot);
            database.ChannelBotAuthorizations.Add(
                new()
                {
                    BroadcasterId = channelId,
                    BotAccountId = bot.Id,
                    AuthorizedAt = now,
                    IsActive = true,
                }
            );
            await database.SaveChangesAsync();
        });
        return (bot.Id, connectionId);
    }
}
