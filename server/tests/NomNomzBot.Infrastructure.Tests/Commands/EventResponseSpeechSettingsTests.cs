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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// The channel's TTS reading settings on the event response path: "skip bot messages" silences an event the bot
/// account itself caused, and "read usernames" off takes the viewer's name out of the spoken announcement.
/// </summary>
public sealed class EventResponseSpeechSettingsTests
{
    private const string Follow = "channel.follow";
    private const string BotTwitchId = "bot-tw";
    private static readonly Guid ChannelId = Guid.Parse("0199f300-0000-7000-8000-00000000e001");

    private static TtsConfigDto Config(bool skipBotMessages, bool readUsernames) =>
        new(
            true,
            "managed",
            "edge",
            null,
            500,
            "everyone",
            skipBotMessages,
            readUsernames,
            false,
            false,
            null,
            true,
            false,
            false,
            null,
            false,
            0,
            null,
            null
        );

    private static async Task<List<TtsSpeakRequest>> SpokenAsync(
        string eventUserId,
        bool skipBotMessages,
        bool readUsernames
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = ChannelId,
                TwitchUserId = "owner-tw",
                Username = "owner",
                UsernameNormalized = "owner",
                DisplayName = "owner",
            }
        );
        db.EventResponses.Add(
            new()
            {
                BroadcasterId = ChannelId,
                EventType = Follow,
                IsEnabled = true,
                FollowsPlatformDefault = false,
                ResponseType = "chat_message",
                Message = "Welcome {user} to the stream",
                SpeakWithTts = true,
            }
        );
        await db.SaveChangesAsync();

        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                call.ArgAt<string>(0)
                    .Replace("{user}", call.ArgAt<IDictionary<string, string>>(1)["user"])
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Config(skipBotMessages, readUsernames)));
        ITwitchBotIdentity bot = Substitute.For<ITwitchBotIdentity>();
        bot.GetBotTwitchUserIdAsync(Arg.Any<CancellationToken>()).Returns(BotTwitchId);
        EventResponseExecutor executor = new(
            db,
            Substitute.For<IPipelineEngine>(),
            templates,
            TestReplyDispatcher.OverProvider(chat),
            new OutboundSanctionAccessor(),
            Substitute.For<IEventResponseOverlayNotifier>(),
            tts,
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance,
            ttsConfig: config,
            botIdentity: bot
        );

        await executor.ExecuteAsync(
            ChannelId,
            Follow,
            eventUserId,
            "Viewer",
            new() { ["user"] = "Viewer" }
        );

        return tts.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync))
            .Select(c => (TtsSpeakRequest)c.GetArguments()[0]!)
            .ToList();
    }

    [Fact]
    public async Task An_event_caused_by_the_bot_account_is_not_spoken_when_skip_bot_messages_is_on()
    {
        (await SpokenAsync(BotTwitchId, skipBotMessages: true, readUsernames: true))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task An_event_caused_by_the_bot_account_is_spoken_when_skip_bot_messages_is_off()
    {
        (await SpokenAsync(BotTwitchId, skipBotMessages: false, readUsernames: true))
            .Should()
            .ContainSingle();
    }

    [Fact]
    public async Task An_event_caused_by_a_viewer_is_spoken_when_skip_bot_messages_is_on()
    {
        (await SpokenAsync("viewer-tw", skipBotMessages: true, readUsernames: true))
            .Should()
            .ContainSingle()
            .Which.Text.Should()
            .Be("Welcome Viewer to the stream");
    }

    [Fact]
    public async Task The_viewers_name_is_not_in_the_spoken_line_when_read_usernames_is_off()
    {
        (await SpokenAsync("viewer-tw", skipBotMessages: true, readUsernames: false))
            .Should()
            .ContainSingle()
            .Which.Text.Should()
            .Be("Welcome to the stream");
    }
}
