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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.EventHandlers;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the recently-removed-chat memory: what it hides, for how long, per channel, and how big it can grow,
/// and that the platform's removal notices feed it.
/// </summary>
public sealed class RetractedChatRegistryTests
{
    private static readonly Guid ChannelA = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
    private static readonly Guid ChannelB = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");

    [Fact]
    public void A_removed_message_id_hides_that_message_only()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);

        registry.RetractMessage(ChannelA, "msg-1");

        registry
            .IsRetracted(ChannelA, "msg-1", "twitch", "user-9", clock.GetUtcNow())
            .Should()
            .BeTrue();
        registry
            .IsRetracted(ChannelA, "msg-2", "twitch", "user-9", clock.GetUtcNow())
            .Should()
            .BeFalse();
    }

    [Fact]
    public void A_removed_message_is_forgotten_after_the_window()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);
        registry.RetractMessage(ChannelA, "msg-1");

        clock.Advance(RetractedChatRegistry.Window - TimeSpan.FromSeconds(1));
        registry.IsRetracted(ChannelA, "msg-1", "twitch", "u", clock.GetUtcNow()).Should().BeTrue();

        clock.Advance(TimeSpan.FromSeconds(2));
        registry
            .IsRetracted(ChannelA, "msg-1", "twitch", "u", clock.GetUtcNow())
            .Should()
            .BeFalse();
    }

    [Fact]
    public void A_removed_kick_person_never_hides_the_twitch_person_with_the_same_id()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);

        registry.RetractUser(ChannelA, "kick", "222");

        registry.IsRetracted(ChannelA, "a", "kick", "222", default).Should().BeTrue();
        registry.IsRetracted(ChannelA, "b", "twitch", "222", default).Should().BeFalse();
    }

    [Fact]
    public void A_removal_in_one_channel_never_hides_a_line_in_another()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);
        DateTimeOffset earlier = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromSeconds(1));

        registry.RetractMessage(ChannelA, "msg-1");
        registry.RetractUser(ChannelA, "twitch", "user-1");
        registry.RetractAll(ChannelA);

        registry.IsRetracted(ChannelB, "msg-1", "twitch", "user-1", earlier).Should().BeFalse();
        registry.IsRetracted(ChannelA, "msg-1", "twitch", "user-1", earlier).Should().BeTrue();
    }

    [Fact]
    public void A_banned_chatter_loses_earlier_lines_but_not_a_line_written_after_the_removal()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);
        DateTimeOffset before = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromSeconds(1));

        registry.RetractUser(ChannelA, "twitch", "user-1");
        clock.Advance(TimeSpan.FromSeconds(1));
        DateTimeOffset after = clock.GetUtcNow();

        registry.IsRetracted(ChannelA, "m", "twitch", "user-1", before).Should().BeTrue();
        registry.IsRetracted(ChannelA, "m", "twitch", "user-1", after).Should().BeFalse();
        registry.IsRetracted(ChannelA, "m", "twitch", "user-2", before).Should().BeFalse();
    }

    [Fact]
    public void A_chat_clear_hides_earlier_lines_of_every_chatter_until_the_window_ends()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);
        DateTimeOffset before = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromSeconds(1));

        registry.RetractAll(ChannelA);

        registry.IsRetracted(ChannelA, "m", "twitch", "anyone", before).Should().BeTrue();
        registry
            .IsRetracted(ChannelA, "m", "twitch", "anyone", clock.GetUtcNow().AddSeconds(1))
            .Should()
            .BeFalse();

        clock.Advance(RetractedChatRegistry.Window + TimeSpan.FromSeconds(1));
        registry.IsRetracted(ChannelA, "m", "twitch", "anyone", before).Should().BeFalse();
    }

    [Fact]
    public void Each_list_keeps_at_most_the_size_bound_and_drops_the_oldest_first()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);

        for (int i = 0; i < RetractedChatRegistry.MaxEntriesPerKind + 5; i++)
        {
            registry.RetractMessage(ChannelA, $"msg-{i}");
            clock.Advance(TimeSpan.FromMilliseconds(1));
        }

        DateTimeOffset now = clock.GetUtcNow();
        registry.IsRetracted(ChannelA, "msg-0", "twitch", "u", now).Should().BeFalse();
        registry.IsRetracted(ChannelA, "msg-4", "twitch", "u", now).Should().BeFalse();
        registry.IsRetracted(ChannelA, "msg-5", "twitch", "u", now).Should().BeTrue();
        registry
            .IsRetracted(
                ChannelA,
                $"msg-{RetractedChatRegistry.MaxEntriesPerKind + 4}",
                "twitch",
                "u",
                now
            )
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task The_platform_removal_notices_feed_the_registry()
    {
        FakeTimeProvider clock = new();
        RetractedChatRegistry registry = new(clock);
        RetractedChatFeedHandler feed = new(registry);
        DateTimeOffset before = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromSeconds(1));

        await feed.HandleAsync(
            new ChatMessageDeletedEvent
            {
                BroadcasterId = ChannelA,
                MessageId = "msg-del",
                DeletedByUserId = "mod-1",
                TargetUserId = "user-1",
            }
        );
        await feed.HandleAsync(
            new ChatUserMessagesClearedEvent
            {
                BroadcasterId = ChannelA,
                TargetUserId = "user-purged",
                TargetUserDisplayName = "Purged",
                TargetUserLogin = "purged",
            }
        );
        await feed.HandleAsync(
            new UserBannedEvent
            {
                BroadcasterId = ChannelA,
                TargetUserId = "user-banned",
                TargetDisplayName = "Banned",
                ModeratorUserId = "mod-1",
            }
        );
        await feed.HandleAsync(
            new UserTimedOutEvent
            {
                BroadcasterId = ChannelA,
                TargetUserId = "user-timed",
                TargetDisplayName = "Timed",
                DurationSeconds = 600,
                ModeratorUserId = "mod-1",
            }
        );

        registry.IsRetracted(ChannelA, "msg-del", "twitch", "x", before).Should().BeTrue();
        registry.IsRetracted(ChannelA, "m", "twitch", "user-purged", before).Should().BeTrue();
        registry.IsRetracted(ChannelA, "m", "twitch", "user-banned", before).Should().BeTrue();
        registry.IsRetracted(ChannelA, "m", "twitch", "user-timed", before).Should().BeTrue();
        registry.IsRetracted(ChannelA, "m", "twitch", "bystander", before).Should().BeFalse();

        await feed.HandleAsync(
            new ChatClearedEvent { BroadcasterId = ChannelA, ClearedByUserId = "mod-1" }
        );
        registry.IsRetracted(ChannelA, "m", "twitch", "bystander", before).Should().BeTrue();
    }
}
