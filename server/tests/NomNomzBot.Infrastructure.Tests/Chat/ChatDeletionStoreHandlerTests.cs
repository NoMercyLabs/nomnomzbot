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
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// The chat-history delete seam: a Twitch chat clear, a single message delete and a per-user purge each
/// soft-delete the stored <see cref="ChatMessage"/> rows (legacy ledger rows 123 and 131), scoped to one channel.
/// </summary>
public sealed class ChatDeletionStoreHandlerTests
{
    private static readonly Guid ChannelA = Guid.CreateVersion7();
    private static readonly Guid ChannelB = Guid.CreateVersion7();
    private static readonly DateTime FirstDelete = new(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly FakeTimeProvider Clock = new(new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero));

    private static ChatMessage Row(
        Guid channel,
        string id,
        string userId,
        DateTime? deletedAt = null
    ) =>
        new()
        {
            Id = id,
            BroadcasterId = channel,
            Provider = "twitch",
            UserId = userId,
            Username = userId,
            DisplayName = userId,
            UserType = "viewer",
            Message = "hi",
            CreatedAt = Clock.GetUtcNow().UtcDateTime - TimeSpan.FromMinutes(5),
            DeletedAt = deletedAt,
        };

    private static async Task<AuthDbContext> SeedAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.ChatMessages.AddRange(
            Row(ChannelA, "a-1", "u-1"),
            Row(ChannelA, "a-2", "u-2"),
            Row(ChannelA, "a-old", "u-1", FirstDelete),
            Row(ChannelB, "b-1", "u-1")
        );
        await db.SaveChangesAsync();
        return db;
    }

    private static Task<List<ChatMessage>> AllAsync(AuthDbContext db) =>
        db.ChatMessages.IgnoreQueryFilters().AsNoTracking().ToListAsync();

    [Fact]
    public async Task Chat_clear_soft_deletes_every_live_message_of_that_channel_only()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatClearedEvent
            {
                BroadcasterId = ChannelA,
                ClearedByUserId = "mod-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        DateTime now = Clock.GetUtcNow().UtcDateTime;
        foreach (string id in new[] { "a-1", "a-2" })
        {
            ChatMessage row = rows.Single(r => r.Id == id);
            row.DeletedAt.Should().Be(now);
            row.UpdatedAt.Should().Be(now);
        }
        rows.Single(r => r.Id == "b-1").DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Chat_clear_preserves_native_notice_and_moderation_feed_rows()
    {
        AuthDbContext db = await SeedAsync();
        ChatMessage notice = Row(ChannelA, "notice:1", "u-1");
        notice.Kind = "notice";
        ChatMessage clearLine = Row(ChannelA, "moderation:1", "mod-1");
        clearLine.Kind = "moderation";
        db.ChatMessages.AddRange(notice, clearLine);
        await db.SaveChangesAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatClearedEvent
            {
                BroadcasterId = ChannelA,
                ClearedByUserId = "mod-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        rows.Single(r => r.Id == "notice:1").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "moderation:1").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "a-1").DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Chat_clear_keeps_the_first_deleted_time_of_an_already_deleted_row()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatClearedEvent
            {
                BroadcasterId = ChannelA,
                ClearedByUserId = "mod-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        rows.Single(r => r.Id == "a-old").DeletedAt.Should().Be(FirstDelete);
    }

    [Fact]
    public async Task Message_delete_soft_deletes_only_that_message()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatMessageDeletedEvent
            {
                BroadcasterId = ChannelA,
                MessageId = "a-1",
                DeletedByUserId = "mod-1",
                TargetUserId = "u-1",
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        rows.Single(r => r.Id == "a-1").DeletedAt.Should().Be(Clock.GetUtcNow().UtcDateTime);
        rows.Single(r => r.Id == "a-2").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "b-1").DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Message_delete_of_an_already_deleted_message_keeps_its_first_time()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatMessageDeletedEvent
            {
                BroadcasterId = ChannelA,
                MessageId = "a-old",
                DeletedByUserId = "mod-1",
                TargetUserId = "u-1",
            }
        );

        (await AllAsync(db)).Single(r => r.Id == "a-old").DeletedAt.Should().Be(FirstDelete);
    }

    [Fact]
    public async Task User_purge_soft_deletes_that_chatters_live_messages_in_that_channel_only()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatUserMessagesClearedEvent
            {
                BroadcasterId = ChannelA,
                TargetUserId = "u-1",
                TargetUserDisplayName = "u-1",
                TargetUserLogin = "u-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        DateTime now = Clock.GetUtcNow().UtcDateTime;
        rows.Single(r => r.Id == "a-1").DeletedAt.Should().Be(now);
        rows.Single(r => r.Id == "a-1").UpdatedAt.Should().Be(now);
        rows.Single(r => r.Id == "a-old").DeletedAt.Should().Be(FirstDelete);
        rows.Single(r => r.Id == "a-2").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "b-1").DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task A_kick_purge_keeps_the_messages_of_the_twitch_person_with_the_same_id()
    {
        AuthDbContext db = await SeedAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatUserMessagesClearedEvent
            {
                BroadcasterId = ChannelA,
                Provider = "kick",
                TargetUserId = "u-1",
                TargetUserDisplayName = "u-1",
                TargetUserLogin = "u-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        (await AllAsync(db)).Single(r => r.Id == "a-1").DeletedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(false, 5, false)] // end-of-stream cleanup: the history stays
    [InlineData(false, 11, true)] // long after the stream: a real clear
    [InlineData(true, 5, true)] // live again: a real clear
    public async Task Chat_clear_keeps_history_only_for_the_cleanup_right_after_a_stream(
        bool isLive,
        int minutesSinceStreamEnd,
        bool expectDeleted
    )
    {
        AuthDbContext db = await SeedAsync();
        db.Channels.Add(
            new Channel
            {
                Id = ChannelA,
                TwitchChannelId = "1",
                Name = "a",
                NameNormalized = "a",
                IsLive = isLive,
            }
        );
        db.Streams.Add(
            new Domain.Stream.Entities.Stream
            {
                Id = "s-1",
                ChannelId = ChannelA,
                StartedAt = Clock.GetUtcNow().AddHours(-3),
                EndedAt = Clock.GetUtcNow().AddMinutes(-minutesSinceStreamEnd),
            }
        );
        await db.SaveChangesAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatClearedEvent
            {
                BroadcasterId = ChannelA,
                ClearedByUserId = string.Empty,
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        ChatMessage row = (await AllAsync(db)).Single(r => r.Id == "a-1");
        (row.DeletedAt is not null).Should().Be(expectDeleted);
    }

    private static ChatMessage At(string id, string userId, TimeSpan before)
    {
        ChatMessage row = Row(ChannelA, id, userId);
        row.CreatedAt = Clock.GetUtcNow().UtcDateTime - before;
        return row;
    }

    private static async Task<AuthDbContext> SeedWindowAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.ChatMessages.AddRange(
            At("old-u1", "u-1", TimeSpan.FromDays(30)),
            At("old-u2", "u-2", TimeSpan.FromHours(2)),
            At("live-u1", "u-1", TimeSpan.FromMinutes(10)),
            At("live-u2", "u-2", TimeSpan.FromMinutes(10))
        );
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Chat_clear_hides_only_messages_inside_the_live_chat_window()
    {
        AuthDbContext db = await SeedWindowAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatClearedEvent
            {
                BroadcasterId = ChannelA,
                ClearedByUserId = "mod-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        DateTime now = Clock.GetUtcNow().UtcDateTime;
        rows.Single(r => r.Id == "old-u1").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "old-u2").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "live-u1").DeletedAt.Should().Be(now);
        rows.Single(r => r.Id == "live-u2").DeletedAt.Should().Be(now);
    }

    [Fact]
    public async Task User_purge_hides_only_that_users_messages_inside_the_live_chat_window()
    {
        AuthDbContext db = await SeedWindowAsync();
        ChatDeletionStoreHandler handler = new(db, Clock);

        await handler.HandleAsync(
            new ChatUserMessagesClearedEvent
            {
                BroadcasterId = ChannelA,
                TargetUserId = "u-1",
                TargetUserDisplayName = "u-1",
                TargetUserLogin = "u-1",
                OccurredAt = Clock.GetUtcNow(),
            }
        );

        List<ChatMessage> rows = await AllAsync(db);
        rows.Single(r => r.Id == "old-u1").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "live-u1").DeletedAt.Should().Be(Clock.GetUtcNow().UtcDateTime);
        rows.Single(r => r.Id == "old-u2").DeletedAt.Should().BeNull();
        rows.Single(r => r.Id == "live-u2").DeletedAt.Should().BeNull();
    }
}
