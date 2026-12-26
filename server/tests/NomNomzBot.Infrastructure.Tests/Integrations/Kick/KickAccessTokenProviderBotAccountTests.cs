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
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Tests.Integrations.Kick;

/// <summary>
/// The streamer's own Kick bot (<c>kick_bot</c>) and the streamer's account are two separate answers: neither
/// one ever stands in for the other.
/// </summary>
public sealed class KickAccessTokenProviderBotAccountTests
{
    private const string StreamerAccount = "554433002";
    private const string BotAccount = "998877001";
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly KickAccess BotAccess = new("bot-token", long.Parse(StreamerAccount));

    private readonly KickTokenProviderFixture _fixture = new();

    private Task<Guid> AddKickChannelAsync() =>
        _fixture.AddChannelAsync(AuthEnums.Platform.Kick, StreamerAccount, Owner);

    [Fact]
    public async Task The_streamers_account_is_returned_even_when_an_own_bot_is_connected()
    {
        Guid kick = await AddKickChannelAsync();
        await _fixture.ConnectStreamerAsync(kick, StreamerAccount, "streamer-token");
        await _fixture.ConnectOwnBotAsync(kick, BotAccount, "bot-token");

        KickAccess? access = await _fixture.Provider.GetAsync(kick);

        access.Should().Be(new KickAccess("streamer-token", long.Parse(StreamerAccount)));
    }

    [Fact]
    public async Task The_own_bot_brings_its_own_token_and_the_streamers_channel()
    {
        Guid kick = await AddKickChannelAsync();
        await _fixture.ConnectStreamerAsync(kick, StreamerAccount, "streamer-token");
        await _fixture.ConnectOwnBotAsync(kick, BotAccount, "bot-token");

        (await _fixture.Provider.GetOwnBotAsync(kick)).Should().Be(BotAccess);
    }

    [Fact]
    public async Task An_own_bot_on_the_streamers_main_channel_is_found()
    {
        Guid kick = await AddKickChannelAsync();
        Guid main = await _fixture.AddChannelAsync(AuthEnums.Platform.Twitch, "twitch-1", Owner);
        await _fixture.ConnectOwnBotAsync(main, BotAccount, "bot-token");

        (await _fixture.Provider.GetOwnBotAsync(kick)).Should().Be(BotAccess);
    }

    [Fact]
    public async Task Another_streamers_own_bot_is_never_used()
    {
        Guid kick = await AddKickChannelAsync();
        Guid otherMain = await _fixture.AddChannelAsync(
            AuthEnums.Platform.Twitch,
            "twitch-2",
            Guid.CreateVersion7()
        );
        await _fixture.ConnectOwnBotAsync(otherMain, BotAccount, "bot-token");

        (await _fixture.Provider.GetOwnBotAsync(kick)).Should().BeNull();
    }

    [Fact]
    public async Task Without_an_own_bot_the_streamers_token_never_takes_its_place()
    {
        Guid kick = await AddKickChannelAsync();
        await _fixture.ConnectStreamerAsync(kick, StreamerAccount, "streamer-token");

        (await _fixture.Provider.GetOwnBotAsync(kick)).Should().BeNull();
    }
}
