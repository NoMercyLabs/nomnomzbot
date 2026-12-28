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

using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Discord;
using NomNomzBot.Infrastructure.Discord.PipelineActions;
using NomNomzBot.Infrastructure.PickLists;
using NomNomzBot.Infrastructure.PickLists.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sound;
using NomNomzBot.Infrastructure.Sound.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Sound;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// A step that runs in the YouTube chat uses what the streamer saved on the main channel: the sound, the random
/// response and the Discord server.
/// </summary>
public sealed class LinkedChannelStepTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Play_sound_plays_the_clip_of_the_main_channel_at_its_volume()
    {
        Guid clip = await LinkedChannelSounds.SaveClipAsync(
            _database,
            LinkedChannelsDatabase.Twitch
        );
        await using AppDbContext db = _database.NewContext();
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        PlaySoundAction action = new(
            LinkedChannelSounds.Service(db),
            overlay,
            new OverlayAudioLane(TimeProvider.System),
            Substitute.For<IChannelRegistry>()
        );

        ActionResult result = await action.ExecuteAsync(
            InYouTubeChat(),
            Step("play_sound", ("clip", LinkedChannelSounds.ClipName))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        SoundPlaybackDto played = overlay
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<SoundPlaybackDto>()
            .Single();
        played.ClipId.Should().Be(clip);
        played.Volume.Should().Be(40);
    }

    [Fact]
    public async Task Play_sound_does_not_find_the_clip_of_another_streamer()
    {
        await LinkedChannelSounds.SaveClipAsync(_database, LinkedChannelsDatabase.UnlinkedYouTube);
        await using AppDbContext db = _database.NewContext();

        Result<SoundPlaybackDto> found = await LinkedChannelSounds
            .Service(db)
            .ResolveForPlaybackAsync(
                LinkedChannelsDatabase.YouTube,
                LinkedChannelSounds.ClipName,
                volumeOverride: null
            );

        found.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Pick_from_list_picks_from_the_random_response_of_the_main_channel()
    {
        await using AppDbContext db = _database.NewContext();
        db.PickLists.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                Name = "greetings",
                Items = ["hi there"],
            }
        );
        await db.SaveChangesAsync();
        IChannelRegistry channels = Substitute.For<IChannelRegistry>();
        channels
            .Get(LinkedChannelsDatabase.YouTube)
            .Returns(LinkedChannelsDatabase.YouTubeInMemory());
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton(channels)
            .AddSingleton<ITemplateResolver>(TestTemplateResolver.Create())
            .AddSingleton<IPickListService>(
                new PickListService(
                    db,
                    Substitute.For<IEventBus>(),
                    Substitute.For<IPipelineStepReferenceScanner>()
                )
            )
            .BuildServiceProvider();
        PipelineExecutionContext context = InYouTubeChat();

        ActionResult result = await ActivatorUtilities
            .CreateInstance<PickFromListAction>(services)
            .ExecuteAsync(context, Step("pick_from_list", ("list", "greetings")));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        context.Variables["pick"].Should().Be("hi there");
    }

    [Fact]
    public async Task Send_discord_message_posts_to_the_server_linked_on_the_main_channel()
    {
        await using AppDbContext db = _database.NewContext();
        db.DiscordGuildConnections.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                GuildId = "guild-1",
                ServerConsentStatus = "approved",
                StreamerEnabled = true,
                BotInstalled = true,
            }
        );
        await db.SaveChangesAsync();
        IDiscordBotGateway gateway = Substitute.For<IDiscordBotGateway>();
        gateway
            .GetPostableGuildChannelsAsync(
                LinkedChannelsDatabase.Twitch,
                "guild-1",
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<DiscordPostableChannelDto>>([
                    new("chan-1", "go-live", 0, null, 0, true, null, null),
                ])
            );
        gateway
            .PostMessageAsync(
                LinkedChannelsDatabase.Twitch,
                "chan-1",
                Arg.Is<DiscordOutboundMessage>(message => message.Content == "We are live"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("posted-1"));
        SendDiscordMessageAction action = new(
            db,
            new DiscordGuildDirectoryService(db, gateway),
            gateway,
            TestTemplateResolver.Create()
        );

        ActionResult result = await action.ExecuteAsync(
            InYouTubeChat(),
            Step(
                "send_discord_message",
                ("server", "guild-1"),
                ("channel", "chan-1"),
                ("message", "We are live")
            )
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        result.Output.Should().Be("posted-1");
    }

    private static PipelineExecutionContext InYouTubeChat() =>
        new()
        {
            BroadcasterId = LinkedChannelsDatabase.YouTube,
            TriggeredByUserId = "UC-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "message-1",
            RawMessage = "!go",
            CancellationToken = default,
        };

    private static ActionDefinition Step(
        string type,
        params (string Name, string Value)[] fields
    ) =>
        new()
        {
            Type = type,
            Parameters = fields.ToDictionary(
                field => field.Name,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };
}
