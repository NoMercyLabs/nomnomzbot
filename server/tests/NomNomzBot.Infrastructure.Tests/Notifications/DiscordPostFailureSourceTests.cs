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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Infrastructure.Notifications;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// A Discord channel post that failed reaches the owner inbox. Home and the header both read this one inbox
/// service, so an item here is what both show. A later good post of the same setting clears it, and a
/// failed DM (a viewer with closed DMs) is not the owner's to fix.
/// </summary>
public sealed class DiscordPostFailureSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000d1");
    private static readonly Guid ConfigId = Guid.Parse("0192b000-0000-7000-8000-0000000000d2");
    private static readonly DateTime FailedAt = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AFailedChannelPost_ShowsAsAFailedDiscordPostItemInTheInbox()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        db.DiscordNotificationDispatches.Add(
            Dispatch("live:1", "failed", FailedAt, "Missing Access")
        );
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(db);

        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        result.IsSuccess.Should().BeTrue();
        ActionRequiredItemDto item = result.Value.Should().ContainSingle().Subject;
        item.Kind.Should().Be("discord_post_failed");
        item.Severity.Should().Be("warning");
        item.TitleKey.Should().Be("attention_discord_post_failed_title");
        item.MessageKey.Should().Be("attention_discord_post_failed_message");
        item.DeepLinkRoute.Should().Be("discord");
        item.DetectedAt.Should().Be(FailedAt);
        item.Parameters.Should().Contain("error", "Missing Access");
        item.Parameters.Should().Contain("trigger", "go_live");
        item.Id.Should().Be($"discord-post-failed:{ConfigId}:{FailedAt.Ticks}");
    }

    [Fact]
    public async Task AGoodPostAfterTheFailure_ClearsTheItem()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        db.DiscordNotificationDispatches.AddRange(
            Dispatch("live:1", "failed", FailedAt, "Missing Access"),
            Dispatch("live:2", "sent", FailedAt.AddHours(1), null)
        );
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(db);

        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailedDirectMessage_DoesNotReachTheInbox()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        db.DiscordNotificationDispatches.AddRange(
            Dispatch("live:1", "sent", FailedAt, null),
            Dispatch("live:1:dm:777", "failed", FailedAt.AddSeconds(1), "Cannot send to user")
        );
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(db);

        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        result.Value.Should().BeEmpty();
    }

    private static DiscordNotificationDispatch Dispatch(
        string dedupeKey,
        string status,
        DateTime at,
        string? error
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = ChannelId,
            NotificationConfigId = ConfigId,
            TriggerType = "go_live",
            DedupeKey = dedupeKey,
            Status = status,
            Error = error,
            DispatchedAt = at,
            CreatedAt = at,
        };
}
