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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A streamer who renamed on Twitch kept the old login on their channel: the switcher listed them twice and the
/// chat player opened a Twitch page that no longer exists (Stoney, 2026-12-09).
/// </summary>
public sealed class ChannelRenameFollowerTests
{
    private readonly AuthDbContext _db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
    private readonly IChannelRegistry _registry = Substitute.For<IChannelRegistry>();
    private readonly RecordingEventBus _bus = new();

    [Fact]
    public async Task A_renamed_streamer_gets_the_new_login_on_the_channel_and_in_the_running_bot()
    {
        Guid channelId = await SeedAsync("tw-1", channelName: "old_name", username: "New_Name");
        ChannelContext context = new()
        {
            BroadcasterId = channelId,
            TwitchChannelId = "tw-1",
            ChannelName = "old_name",
        };
        _registry.Get(channelId).Returns(context);

        int renamed = await ChannelRenameFollower.FollowAsync(_db, _registry, _bus, default);

        renamed.Should().Be(1);
        Channel channel = await _db.Channels.AsNoTracking().SingleAsync();
        channel.Name.Should().Be("New_Name");
        channel.NameNormalized.Should().Be("new_name");
        context.ChannelName.Should().Be("New_Name");
        ChannelConfigChangedEvent signal = _bus
            .Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        signal.BroadcasterId.Should().Be(channelId);
        signal.Domain.Should().Be("channels");
    }

    [Theory]
    [InlineData("same_name", false)] // nothing changed
    [InlineData("tw-1", false)] // a placeholder row: the id stands in for the name
    [InlineData("deleted_1", true)] // an erased person
    public async Task A_name_that_is_no_rename_leaves_the_channel_alone(
        string username,
        bool anonymized
    )
    {
        await SeedAsync("tw-1", channelName: "same_name", username, anonymized);

        int renamed = await ChannelRenameFollower.FollowAsync(_db, _registry, _bus, default);

        renamed.Should().Be(0);
        (await _db.Channels.AsNoTracking().SingleAsync()).Name.Should().Be("same_name");
        _bus.Published.Should().BeEmpty();
    }

    private async Task<Guid> SeedAsync(
        string twitchId,
        string channelName,
        string username,
        bool anonymized = false
    )
    {
        User owner = new()
        {
            TwitchUserId = twitchId,
            Username = username,
            UsernameNormalized = username.ToLowerInvariant(),
            DisplayName = username,
            IsAnonymized = anonymized,
        };
        Channel channel = new()
        {
            OwnerUserId = owner.Id,
            TwitchChannelId = twitchId,
            ExternalChannelId = twitchId,
            Name = channelName,
            NameNormalized = channelName,
        };
        _db.Users.Add(owner);
        _db.Channels.Add(channel);
        await _db.SaveChangesAsync();
        return channel.Id;
    }
}
