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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// With the YouTube channel open, Discord reads as connected through the main channel's server, and only the
/// main channel can disconnect it.
/// </summary>
public sealed class DiscordLinkedChannelTests : IDisposable
{
    private const string Refusal =
        "Discord is linked to your main channel. Open that channel to disconnect it.";
    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task The_main_channels_server_shows_and_goes_before_the_channels_own()
    {
        await SaveServerAsync(LinkedChannelsDatabase.Twitch, "main server");
        await SaveServerAsync(LinkedChannelsDatabase.YouTube, "own server");

        ConnectionStateDto discord = await ReadDiscordAsync();

        discord.Connected.Should().BeTrue();
        discord.AccountName.Should().Be("main server");
    }

    [Fact]
    public async Task A_deleted_server_and_another_streamers_server_do_not_show()
    {
        await SaveServerAsync(LinkedChannelsDatabase.Twitch, "old server", DateTime.UtcNow);
        await SaveServerAsync(LinkedChannelsDatabase.UnlinkedYouTube, "stranger server");

        ConnectionStateDto discord = await ReadDiscordAsync();

        discord.Connected.Should().BeFalse();
        discord.AccountName.Should().BeNull();
    }

    [Fact]
    public async Task Disconnect_and_its_preview_are_refused_for_the_main_channels_server()
    {
        await SaveServerAsync(LinkedChannelsDatabase.Twitch, "main server");

        Result disconnect = await PrepareAsync(LinkedChannelsDatabase.YouTube);
        Result<BlastRadiusDto> preview = await PreviewAsync(LinkedChannelsDatabase.YouTube);

        disconnect.ErrorCode.Should().Be("DISCORD_ON_MAIN_CHANNEL");
        disconnect.ErrorMessage.Should().Be(Refusal);
        preview.ErrorCode.Should().Be("DISCORD_ON_MAIN_CHANNEL");
        preview.ErrorMessage.Should().Be(Refusal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_channel_that_holds_the_server_may_disconnect_it(bool onMainChannel)
    {
        Guid channel = onMainChannel switch
        {
            true => LinkedChannelsDatabase.Twitch,
            false => LinkedChannelsDatabase.YouTube,
        };
        await SaveServerAsync(channel, "server");

        (await PrepareAsync(channel)).IsSuccess.Should().BeTrue();
        (await PreviewAsync(channel)).IsSuccess.Should().BeTrue();
    }

    private async Task<ConnectionStateDto> ReadDiscordAsync()
    {
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        ConnectionStateService service = new(
            db,
            new OAuthProviderRegistry(new ConfigurationBuilder().Build())
        );
        return (await service.GetStatesAsync(LinkedChannelsDatabase.YouTube))["discord"];
    }

    private async Task<Result> PrepareAsync(Guid channel)
    {
        await using AppDbContext db = _database.NewRequestContext(channel);
        return await new StreamingPlatformService(
            db,
            Substitute.For<ITwitchEventSubService>()
        ).PrepareDisconnectAsync(channel, "discord");
    }

    private async Task<Result<BlastRadiusDto>> PreviewAsync(Guid channel)
    {
        await using AppDbContext db = _database.NewRequestContext(channel);
        return await new IntegrationBlastRadiusService(
            db,
            new PipelineStepReferenceScanner(db)
        ).GetDisconnectBlastRadiusAsync(channel, "discord");
    }

    private async Task SaveServerAsync(Guid channel, string name, DateTime? deletedAt = null)
    {
        await using AppDbContext db = _database.NewContext();
        db.DiscordGuildConnections.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channel,
                GuildId = name,
                GuildName = name,
                DeletedAt = deletedAt,
            }
        );
        await db.SaveChangesAsync();
    }
}
