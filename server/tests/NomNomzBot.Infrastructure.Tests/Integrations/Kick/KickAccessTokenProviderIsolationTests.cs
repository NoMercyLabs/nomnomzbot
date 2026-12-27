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
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;

namespace NomNomzBot.Infrastructure.Tests.Integrations.Kick;

/// <summary>
/// Which stored <c>kick</c> connection may act for a Kick channel: its own row, the row on the same
/// streamer's main channel, or the sign-in row, and only for the channel's own Kick account. A row of
/// another streamer never qualifies, even for the same account.
/// </summary>
public sealed class KickAccessTokenProviderIsolationTests
{
    private const string Account = "554433002";
    private static readonly Guid Owner = Guid.CreateVersion7();

    private readonly KickTokenProviderFixture _fixture = new();

    private Task<Guid> AddKickChannelAsync() =>
        _fixture.AddChannelAsync(AuthEnums.Platform.Kick, Account, Owner);

    private Task<Guid> AddMainChannelAsync(Guid ownerId) =>
        _fixture.AddChannelAsync(AuthEnums.Platform.Twitch, "twitch-1", ownerId);

    [Fact]
    public async Task A_connection_on_another_streamers_kick_channel_is_never_used()
    {
        Guid kick = await AddKickChannelAsync();
        Guid other = await _fixture.AddChannelAsync(
            AuthEnums.Platform.Kick,
            Account,
            Guid.CreateVersion7()
        );
        await _fixture.ConnectStreamerAsync(other, Account, "other-token");

        (await _fixture.Provider.GetAsync(kick)).Should().BeNull();
    }

    [Fact]
    public async Task The_channels_own_row_wins_over_the_main_channel_and_the_sign_in_row()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await AddMainChannelAsync(Owner);
        await _fixture.ConnectStreamerAsync(channelId: null, Account, "login-token");
        await _fixture.ConnectStreamerAsync(main, Account, "main-token");
        await _fixture.ConnectStreamerAsync(kick, Account, "kick-token");

        KickAccess? access = await _fixture.Provider.GetAsync(kick);

        access.Should().Be(new KickAccess("kick-token", long.Parse(Account)));
    }

    [Fact]
    public async Task The_sign_in_row_is_used_when_no_channel_has_a_connection()
    {
        Guid kick = await AddKickChannelAsync();
        await _fixture.ConnectStreamerAsync(channelId: null, Account, "login-token");

        KickAccess? access = await _fixture.Provider.GetAsync(kick);

        access.Should().Be(new KickAccess("login-token", long.Parse(Account)));
    }

    [Fact]
    public async Task A_connection_on_the_streamers_main_channel_is_found_before_the_sign_in_row()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await AddMainChannelAsync(Owner);
        await _fixture.ConnectStreamerAsync(channelId: null, Account, "login-token");
        await _fixture.ConnectStreamerAsync(main, Account, "main-token");

        KickAccess? access = await _fixture.Provider.GetAsync(kick);

        access.Should().Be(new KickAccess("main-token", long.Parse(Account)));
    }

    [Fact]
    public async Task A_connection_on_another_streamers_main_channel_is_never_used()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await AddMainChannelAsync(Guid.CreateVersion7());
        await _fixture.ConnectStreamerAsync(main, Account, "other-token");

        (await _fixture.Provider.GetAsync(kick)).Should().BeNull();
    }

    [Fact]
    public async Task Another_kick_account_on_the_main_channel_is_never_used()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await AddMainChannelAsync(Owner);
        await _fixture.ConnectStreamerAsync(main, "777", "second-account-token");

        (await _fixture.Provider.GetAsync(kick)).Should().BeNull();
    }

    [Fact]
    public async Task A_removed_connection_on_the_main_channel_is_never_used()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await AddMainChannelAsync(Owner);
        Guid connectionId = await _fixture.ConnectStreamerAsync(main, Account, "main-token");
        IntegrationConnection connection = await _fixture.Db.IntegrationConnections.SingleAsync(
            row => row.Id == connectionId
        );
        connection.DeletedAt = DateTime.UtcNow;
        await _fixture.Db.SaveChangesAsync();

        (await _fixture.Provider.GetAsync(kick)).Should().BeNull();
    }
}
