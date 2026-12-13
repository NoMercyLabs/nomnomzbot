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
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban takes the banned viewer's management role (editor, moderator) in that channel away.</summary>
public sealed class DashboardAccessPurgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000b001");
    private static readonly Guid OtherChannel = Guid.Parse("0192d000-0000-7000-8000-00000000b002");
    private static readonly Guid Troll = Guid.Parse("0192d000-0000-7000-8000-00000000b0a1");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static ChannelMembership Membership(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            UserId = Troll,
            ManagementRole = ManagementRole.Moderator,
            LevelValue = ManagementRole.Moderator.ToLevel(),
            Source = MembershipSource.BotGrant,
            GrantedAt = Now.UtcDateTime,
        };

    [Fact]
    public async Task A_ban_removes_the_management_role_of_the_banned_viewer_in_that_channel_only()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(Now);
        MembershipService membership = new(
            db,
            new RoleResolver(
                db,
                clock,
                Substitute.For<IActAsMembershipOverlay>(),
                Substitute.For<NomNomzBot.Application.Abstractions.Auth.IViewAsScope>()
            ),
            bus,
            clock
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = Troll,
                Provider = AuthEnums.Platform.Twitch,
                ProviderUserId = "troll-1",
                ProviderUsername = "troll",
            }
        );
        db.ChannelMemberships.AddRange(Membership(Channel), Membership(OtherChannel));
        await db.SaveChangesAsync();
        DashboardAccessPurge sut = new(db, membership);

        int removed = await sut.PurgeAsync(
            new(Channel, AuthEnums.Platform.Twitch, "troll-1", "Troll", "troll", "mod-1")
        );

        removed.Should().Be(1);
        List<Guid> active = await db
            .ChannelMemberships.IgnoreQueryFilters()
            .Where(m => m.UserId == Troll && m.DeletedAt == null)
            .Select(m => m.BroadcasterId)
            .ToListAsync();
        active.Should().Equal(OtherChannel);
        bus.Published.OfType<ManagementRoleChangedEvent>()
            .Should()
            .ContainSingle(e => e.BroadcasterId == Channel && e.NewRole == null);
    }
}
