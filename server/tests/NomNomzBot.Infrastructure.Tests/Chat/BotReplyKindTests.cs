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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A bot chat message keeps the kind and the asking message its sender gave it, from the sender through the
/// platform echo to the stored history; a command message keeps what its run did.
/// </summary>
public sealed class BotReplyKindTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();

    [Fact]
    public void The_echo_of_a_tagged_reply_carries_its_kind_and_asking_message_through_prefix_and_markers()
    {
        BotMessageTagLedger ledger = new(new FakeTimeProvider());
        ledger.Tag(Broadcaster, "The coin is heads", new(BotReplyKinds.Fun, "msg-ask-1"));

        BotMessageTag? found = ledger.Find(
            Broadcaster,
            BotEmittedLine.Stamp("[bot] The coin is heads") + OutboundChatShaper.VariationMarker
        );

        found.Should().Be(new BotMessageTag(BotReplyKinds.Fun, "msg-ask-1"));
    }

    [Fact]
    public async Task A_viewer_who_types_the_same_words_as_the_bot_gets_no_kind()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        BotMessageTagLedger ledger = new(new FakeTimeProvider());
        ledger.Tag(Broadcaster, "The coin is heads", new(BotReplyKinds.Fun, "msg-ask-3"));

        await new ChatMessagePersistenceHandler(db, null, ledger).HandleAsync(
            Message("viewer-1", "The coin is heads")
        );

        ChatMessage row = await db.ChatMessages.SingleAsync();
        row.BotReplyKind.Should().BeNull();
        row.AnswersMessageId.Should().BeNull();
    }

    [Fact]
    public async Task An_untagged_bot_line_is_stored_once_as_need_to_know_and_is_no_command()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ChatMessagePersistenceHandler handler = new(
            db,
            null,
            new BotMessageTagLedger(new FakeTimeProvider())
        );
        BotChatLineReceivedEvent line = BotChatLineReceivedEvent.Of(
            Message("bot-raid-1", "!raid https://twitch.tv/x")
        );

        await handler.HandleAsync(line);
        await handler.HandleAsync(line);

        ChatMessage row = await db.ChatMessages.SingleAsync();
        row.Id.Should().Be("bot-raid-1");
        row.Message.Should().Be("!raid https://twitch.tv/x");
        row.Kind.Should().Be("message");
        row.BotReplyKind.Should().Be(BotReplyKinds.NeedToKnow);
        row.AnswersMessageId.Should().BeNull();
        row.IsCommand.Should().BeFalse();
    }

    [Fact]
    public void A_tag_is_forgotten_after_its_lifetime_and_never_crosses_channels()
    {
        FakeTimeProvider clock = new();
        BotMessageTagLedger ledger = new(clock);
        ledger.Tag(Broadcaster, "Queued: Song", new(BotReplyKinds.NeedToKnow, "msg-1"));
        string echo = BotEmittedLine.Stamp("Queued: Song");

        BotMessageTag? otherChannel = ledger.Find(Guid.CreateVersion7(), echo);
        clock.Advance(BotMessageTagLedger.Lifetime + TimeSpan.FromSeconds(1));
        BotMessageTag? expired = ledger.Find(Broadcaster, echo);

        otherChannel.Should().BeNull();
        expired.Should().BeNull();
    }

    [Fact]
    public async Task The_stored_bot_line_keeps_its_kind_and_the_message_it_answers()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        BotMessageTagLedger ledger = new(new FakeTimeProvider());
        ledger.Tag(Broadcaster, "hug sent", new(BotReplyKinds.Fun, "msg-ask-2"));
        ChatMessagePersistenceHandler handler = new(db, null, ledger);

        await handler.HandleAsync(BotChatLineReceivedEvent.Of(Message("bot-echo-1", "hug sent")));

        ChatMessage row = await db.ChatMessages.SingleAsync();
        row.BotReplyKind.Should().Be(BotReplyKinds.Fun);
        row.AnswersMessageId.Should().Be("msg-ask-2");
    }

    [Fact]
    public async Task A_command_run_is_stored_on_the_message_that_asked_for_it()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ChatMessagePersistenceHandler(db).HandleAsync(Message("msg-sr-9", "!sr tune"));
        CommandOutcomePersistenceHandler handler = new(db);
        SongRequestOutcome song = new(
            true,
            null,
            "Tune",
            "Artist",
            "spotify",
            3,
            "https://open.spotify.com/track/1",
            "https://i.scdn.co/image/1"
        );

        await handler.HandleAsync(
            new CommandExecutedEvent
            {
                BroadcasterId = Broadcaster,
                CommandName = "sr",
                UserId = "u-1",
                Username = "viewer",
                UserDisplayName = "Viewer",
                Succeeded = true,
                MessageId = "msg-sr-9",
                Arguments = "tune",
                Outcome = new() { Effects = [CommandEffects.SongRequest], SongRequest = song },
            }
        );

        ChatMessage row = await db.ChatMessages.SingleAsync();
        StoredCommandRun? run = StoredCommandRun.FromJson(row.CommandOutcomeJson);
        run.Should().NotBeNull();
        run.CommandName.Should().Be("sr");
        run.Arguments.Should().Be("tune");
        run.Succeeded.Should().BeTrue();
        run.Outcome.SongRequest.Should().Be(song);
    }

    [Fact]
    public void A_stored_run_that_cannot_be_read_gives_no_outcome()
    {
        StoredCommandRun? run = StoredCommandRun.FromJson("{not json");

        run.Should().BeNull();
    }

    private static ChatMessageReceivedEvent Message(string messageId, string text) =>
        new()
        {
            OccurredAt = DateTimeOffset.UtcNow,
            BroadcasterId = Broadcaster,
            MessageId = messageId,
            Provider = AuthEnums.Platform.Twitch,
            TwitchBroadcasterId = "998877",
            UserId = "u-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = text,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
            MessageType = "text",
        };
}
