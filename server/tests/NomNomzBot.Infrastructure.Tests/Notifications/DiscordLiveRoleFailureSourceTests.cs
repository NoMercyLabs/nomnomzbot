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

/// <summary>A live role the bot could not change reaches the owner inbox, and leaves it once a change works.</summary>
public sealed class DiscordLiveRoleFailureSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000e1");
    private static readonly DateTime FailedAt = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AFailedLiveRole_ShowsInTheInbox_UntilItWorks()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        DiscordLiveRoleConfig config = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = ChannelId,
            GuildConnectionId = Guid.CreateVersion7(),
            RoleId = "role-live",
            DiscordMemberId = "member-owner",
            Enabled = true,
            LastErrorCode = "DISCORD_ROLE_HIERARCHY",
            LastErrorAt = FailedAt,
        };
        db.DiscordLiveRoleConfigs.Add(config);
        await db.SaveChangesAsync();

        Result<List<ActionRequiredItemDto>> failed = await ActionRequiredInboxHarness
            .Create(db)
            .GetItemsAsync(ChannelId);

        ActionRequiredItemDto item = failed.Value.Should().ContainSingle().Subject;
        item.Id.Should().Be($"discord-live-role-failed:{config.Id}:{FailedAt.Ticks}");
        item.Kind.Should().Be("discord_live_role_failed");
        item.DeepLinkRoute.Should().Be("discord");

        config.LastErrorCode = null;
        config.LastErrorAt = null;
        await db.SaveChangesAsync();

        Result<List<ActionRequiredItemDto>> healed = await ActionRequiredInboxHarness
            .Create(db)
            .GetItemsAsync(ChannelId);
        healed.Value.Should().BeEmpty();
    }
}
