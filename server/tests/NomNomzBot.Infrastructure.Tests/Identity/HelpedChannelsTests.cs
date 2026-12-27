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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The channel list and the arrival name the same helped channels: a role or a dashboard permit shows the
/// channel, and it is gone once that is taken back or has ended.
/// </summary>
public sealed class HelpedChannelsTests
{
    private const string PollsAction = "chatpolls:write";
    private const string SongAction = "music:request:add";

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task A_channel_shows_while_a_role_or_dashboard_permit_lasts_and_not_after(
        string provider
    )
    {
        Guid? requestTenant = null;
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(_ => requestTenant);
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider, tenant);
        FakeTimeProvider clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

        User streamer = OneOwnerManyPlatformChannelsTests.NewOwner("streamer", "tw-1");
        User moderator = OneOwnerManyPlatformChannelsTests.NewOwner("moderator", "tw-2");
        User editor = OneOwnerManyPlatformChannelsTests.NewOwner("editor", "tw-3");
        User oldBroadcaster = OneOwnerManyPlatformChannelsTests.NewOwner("old", "tw-4");
        User guestEditor = OneOwnerManyPlatformChannelsTests.NewOwner("guest", "tw-5");
        User pollHelper = OneOwnerManyPlatformChannelsTests.NewOwner("polls", "tw-6");
        User songViewer = OneOwnerManyPlatformChannelsTests.NewOwner("songs", "tw-7");
        Channel channel = OneOwnerManyPlatformChannelsTests.NewChannel(
            streamer,
            AuthEnums.Platform.Twitch,
            "tw-1",
            clock.GetUtcNow().UtcDateTime
        );
        store.Db.Users.AddRange(
            streamer,
            moderator,
            editor,
            oldBroadcaster,
            guestEditor,
            pollHelper,
            songViewer
        );
        store.Db.Channels.Add(channel);
        store.Db.ActionDefinitions.AddRange(
            Action(PollsAction, AuthPlane.Management),
            Action(SongAction, AuthPlane.Community)
        );
        // The Twitch roster row stays behind when the role is taken back; it gives no access.
        store.Db.ChannelModerators.Add(
            new()
            {
                ChannelId = channel.Id,
                UserId = moderator.Id,
                GrantedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        store.Db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = channel.Id,
                UserId = oldBroadcaster.Id,
                ManagementRole = ManagementRole.Broadcaster,
                LevelValue = ManagementRole.Broadcaster.ToLevel(),
                Source = MembershipSource.BotGrant,
                GrantedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await store.Db.SaveChangesAsync();

        RoleResolver roles = new(
            store.Db,
            clock,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        MembershipService memberships = new(store.Db, roles, new RecordingEventBus(), clock);
        PermitService permits = new(store.Db, roles, new RecordingEventBus(), clock);
        ChannelService channels = OneOwnerManyPlatformChannelsTests.BuildChannelService(
            store.Db,
            clock
        );
        ArrivalService arrivals = new(store.Db, clock);

        requestTenant = channel.Id;
        foreach (
            (User person, ManagementRole role) in new[]
            {
                (moderator, ManagementRole.Moderator),
                (editor, ManagementRole.Editor),
            }
        )
            (
                await memberships.SetManagementRoleAsync(
                    channel.Id,
                    person.Id,
                    role,
                    MembershipSource.BotGrant,
                    streamer.Id
                )
            )
                .IsSuccess.Should()
                .BeTrue();
        (
            await permits.GrantRoleAsync(
                channel.Id,
                guestEditor.Id,
                ManagementRole.Editor,
                streamer.Id,
                expiresAt: null,
                reason: null
            )
        )
            .IsSuccess.Should()
            .BeTrue();
        foreach (
            (User person, string action) in new[]
            {
                (pollHelper, PollsAction),
                (songViewer, SongAction),
            }
        )
            (
                await permits.GrantCapabilityAsync(
                    channel.Id,
                    person.Id,
                    action,
                    streamer.Id,
                    expiresAt: clock.GetUtcNow().UtcDateTime.AddHours(1),
                    reason: null
                )
            )
                .IsSuccess.Should()
                .BeTrue();

        // The list is read while the request stands on another channel.
        requestTenant = Guid.NewGuid();
        foreach (
            (User person, string role) in new[]
            {
                (streamer, "broadcaster"),
                (moderator, "moderator"),
                (editor, "editor"),
                (oldBroadcaster, "editor"),
                (guestEditor, "editor"),
                (pollHelper, "permit"),
            }
        )
        {
            Result<PagedList<ChannelSummaryDto>> list = await channels.GetChannelsAsync(
                person.Id.ToString(),
                new PaginationParams()
            );
            Result<ArrivalDto> arrival = await arrivals.GetAsync(person.Id);

            list.Value.Items.Select(row => (Guid.Parse(row.Id), row.Role))
                .Should()
                .Equal([(channel.Id, role)], person.Username);
            arrival
                .Value.Channels.Select(row => (row.Id, row.Role))
                .Should()
                .Equal([(channel.Id, role)], person.Username);
        }
        (await channels.GetChannelsAsync(songViewer.Id.ToString(), new PaginationParams()))
            .Value.Items.Should()
            .BeEmpty();
        (await arrivals.GetAsync(songViewer.Id)).Value.Channels.Should().BeEmpty();

        requestTenant = channel.Id;
        foreach (User person in new[] { moderator, editor, oldBroadcaster })
            (await memberships.RemoveManagementRoleAsync(channel.Id, person.Id, streamer.Id))
                .IsSuccess.Should()
                .BeTrue();
        (await permits.RevokeAsync(channel.Id, guestEditor.Id, null, streamer.Id))
            .IsSuccess.Should()
            .BeTrue();
        clock.Advance(TimeSpan.FromHours(2));

        requestTenant = Guid.NewGuid();
        foreach (
            User person in new[] { moderator, editor, oldBroadcaster, guestEditor, pollHelper }
        )
        {
            Result<PagedList<ChannelSummaryDto>> list = await channels.GetChannelsAsync(
                person.Id.ToString(),
                new PaginationParams()
            );
            Result<ArrivalDto> arrival = await arrivals.GetAsync(person.Id);

            list.Value.Items.Should().BeEmpty(person.Username);
            arrival.Value.Channels.Should().BeEmpty(person.Username);
        }
    }

    private static ActionDefinition Action(string key, AuthPlane plane) =>
        new()
        {
            ActionKey = key,
            Plane = plane,
            FloorTier = DangerTier.Low,
            IsGrantableViaPermit = true,
        };
}
