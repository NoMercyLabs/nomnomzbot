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

using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>Only a person with access to a channel's dashboard receives that channel's dashboard feed.</summary>
public sealed class DashboardJoinAccessTests : IAsyncLifetime
{
    private const string Sentinel = "Sentinel";

    private static readonly Guid Person = Guid.Parse("0192c000-0000-7000-8000-000000000f01");

    private static readonly string BaseFeed = $"channel-{LiveAccessHost.OwnerChannel}";

    private LiveAccessHost _live = null!;

    public async Task InitializeAsync()
    {
        _live = await LiveAccessHost.StartAsync();
        await _live.Host.SeedAsync(db =>
        {
            db.Users.Add(
                new()
                {
                    Id = Person,
                    TwitchUserId = "900000f01",
                    Username = "person",
                    UsernameNormalized = "person",
                    DisplayName = "person",
                }
            );
            return Task.CompletedTask;
        });
    }

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task A_signed_in_person_without_a_role_is_refused_and_gets_no_event()
    {
        await ShouldBeRefusedAsync(Person);
    }

    [Fact]
    public async Task A_platform_admin_without_a_role_is_refused_and_gets_no_event()
    {
        await ShouldBeRefusedAsync(LiveAccessHost.Admin);
    }

    [Fact]
    public async Task A_vip_of_the_channel_is_refused_and_gets_no_event()
    {
        await AddStandingAsync(CommunityStanding.Vip);

        await ShouldBeRefusedAsync(Person);
    }

    [Fact]
    public async Task A_network_blocked_moderator_is_refused_and_gets_no_event()
    {
        // Sign-in refuses a blocked account, so the token exists before the block.
        string token = await _live.TokenAsync(LiveAccessHost.Moderator);
        await _live.Host.SeedAsync(db =>
        {
            db.Set<NetworkBlock>()
                .Add(
                    new()
                    {
                        TargetUserId = LiveAccessHost.Moderator,
                        TargetTwitchUserId = "900000d01",
                        Justification = "abuse",
                        AppliedByPrincipalId = Guid.NewGuid(),
                        AppliedAt = DateTime.UtcNow,
                    }
                );
            return Task.CompletedTask;
        });

        await ShouldRefuseAsync(token);
    }

    [Theory]
    [InlineData(ManagementRole.Moderator)]
    [InlineData(ManagementRole.LeadModerator)]
    [InlineData(ManagementRole.Editor)]
    public async Task Every_management_role_joins_and_gets_the_feed(ManagementRole role)
    {
        await _live.Host.SeedAsync(db =>
        {
            db.ChannelMemberships.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    UserId = Person,
                    ManagementRole = role,
                    LevelValue = role.ToLevel(),
                    Source = MembershipSource.TwitchBadge,
                    GrantedAt = DateTime.UtcNow,
                }
            );
            return Task.CompletedTask;
        });

        await ShouldJoinAsync(await _live.TokenAsync(Person));
    }

    [Fact]
    public async Task The_owner_joins_and_gets_the_feed()
    {
        await ShouldJoinAsync(await _live.TokenAsync(LiveAccessHost.Owner));
    }

    [Fact]
    public async Task An_operator_acting_as_the_owner_joins_and_gets_the_feed()
    {
        await _live.GrantSupportAccessAsync();

        await ShouldJoinAsync(await _live.ActAsOwnerTokenAsync());
    }

    [Fact]
    public async Task A_person_with_a_permitted_role_joins_and_gets_the_feed()
    {
        await _live.Host.SeedAsync(db =>
        {
            db.PermitGrants.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    UserId = Person,
                    GrantType = PermitGrantType.Role,
                    GrantedRole = ManagementRole.Editor,
                    GrantedByUserId = LiveAccessHost.Owner,
                }
            );
            return Task.CompletedTask;
        });

        await ShouldJoinAsync(await _live.TokenAsync(Person));
    }

    [Fact]
    public async Task A_person_with_one_permitted_management_action_joins_and_gets_the_feed()
    {
        await _live.Host.SeedAsync(async db =>
        {
            ActionDefinition action = await db.ActionDefinitions.SingleAsync(a =>
                a.ActionKey == "quotes:write"
            );
            db.PermitGrants.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    UserId = Person,
                    GrantType = PermitGrantType.Capability,
                    ActionDefinitionId = action.Id,
                    GrantedByUserId = LiveAccessHost.Owner,
                }
            );
        });

        await ShouldJoinAsync(await _live.TokenAsync(Person));
    }

    [Fact]
    public async Task A_vip_who_was_given_a_read_right_joins_and_gets_the_feed()
    {
        await AddStandingAsync(CommunityStanding.Vip);
        await _live.Host.SeedAsync(async db =>
        {
            ActionDefinition read = await db.ActionDefinitions.SingleAsync(a =>
                a.ActionKey == "dashboard:read"
            );
            db.ChannelActionOverrides.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    ActionDefinitionId = read.Id,
                    OverrideLevel = CommunityStanding.Vip.ToLevel(),
                }
            );
        });

        await ShouldJoinAsync(await _live.TokenAsync(Person));
    }

    [Fact]
    public async Task A_removed_moderator_who_subscribed_to_no_class_loses_the_base_feed()
    {
        await using HubTestClient client = await _live.DashboardAsync(
            await _live.TokenAsync(LiveAccessHost.Moderator)
        );
        JsonNode joined = (
            await client.InvokeAsync(
                "Subscribe",
                LiveAccessHost.OwnerChannel.ToString(),
                Array.Empty<string>()
            )
        )!;
        joined["success"]!.GetValue<bool>().Should().BeTrue();

        await RemoveModeratorAsync();

        await ShouldHaveEndedAsync(client);
    }

    [Fact]
    public async Task A_removed_moderator_who_also_watches_viewer_chat_keeps_only_viewer_chat()
    {
        await using HubTestClient client = await _live.DashboardAsync(
            await _live.TokenAsync(LiveAccessHost.Moderator)
        );
        string channel = LiveAccessHost.OwnerChannel.ToString();
        JsonNode chat = (await client.InvokeAsync("JoinViewerChat", channel))!;
        chat["success"]!.GetValue<bool>().Should().BeTrue();
        JsonNode joined = (await client.InvokeAsync("JoinChannel", channel))!;
        joined["success"]!.GetValue<bool>().Should().BeTrue();

        await RemoveModeratorAsync();

        await ShouldHaveEndedAsync(client);
        await SendToGroupAsync(ViewerChatEvents.Group(channel), "viewer chat");
        (await NextSentinelAsync(client)).Should().Be("viewer chat");
    }

    private async Task ShouldBeRefusedAsync(Guid userId) =>
        await ShouldRefuseAsync(await _live.TokenAsync(userId));

    private async Task ShouldRefuseAsync(string token)
    {
        await using HubTestClient client = await _live.DashboardAsync(token);
        string channel = LiveAccessHost.OwnerChannel.ToString();

        JsonNode joined = (await client.InvokeAsync("JoinChannel", channel))!;
        JsonNode subscribed = (await client.InvokeAsync("Subscribe", channel, new[] { "chat" }))!;
        await SendToGroupAsync(BaseFeed, "channel feed");
        await SendToGroupAsync($"{BaseFeed}:chat", "chat feed");
        await SendToAllAsync("after");

        (await NextSentinelAsync(client)).Should().Be("after");
        joined["success"]!.GetValue<bool>().Should().BeFalse();
        joined["error"]!.GetValue<string>().Should().Be("Access denied");
        subscribed["success"]!.GetValue<bool>().Should().BeFalse();
    }

    private async Task ShouldJoinAsync(string token)
    {
        await using HubTestClient client = await _live.DashboardAsync(token);

        JsonNode joined = (
            await client.InvokeAsync("JoinChannel", LiveAccessHost.OwnerChannel.ToString())
        )!;
        await SendToGroupAsync(BaseFeed, "channel feed");

        joined["success"]!.GetValue<bool>().Should().BeTrue();
        (await NextSentinelAsync(client)).Should().Be("channel feed");
    }

    private async Task ShouldHaveEndedAsync(HubTestClient client)
    {
        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be("ChannelAccessChanged");
        arguments[0]!["hasAccess"]!.GetValue<bool>().Should().BeFalse();

        await SendToGroupAsync(BaseFeed, "channel feed");
        await SendToGroupAsync($"{BaseFeed}:chat", "chat feed");
        await SendToAllAsync("after");
        (await NextSentinelAsync(client)).Should().Be("after");
    }

    private Task AddStandingAsync(CommunityStanding standing) =>
        _live.Host.SeedAsync(db =>
        {
            db.ChannelCommunityStandings.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    UserId = Person,
                    Standing = standing,
                    LevelValue = standing.ToLevel(),
                    Source = StandingSource.ChatTags,
                }
            );
            return Task.CompletedTask;
        });

    private Task RemoveModeratorAsync() =>
        _live.Host.SeedAsync(async db =>
            db.ChannelMemberships.Remove(
                await db
                    .ChannelMemberships.IgnoreQueryFilters()
                    .SingleAsync(m => m.BroadcasterId == LiveAccessHost.OwnerChannel)
            )
        );

    private Task SendToGroupAsync(string group, string marker) =>
        Hub().Clients.Group(group).SendAsync(Sentinel, marker);

    private Task SendToAllAsync(string marker) => Hub().Clients.All.SendAsync(Sentinel, marker);

    private IHubContext<DashboardHub> Hub() =>
        _live.Host.Services.GetRequiredService<IHubContext<DashboardHub>>();

    private static async Task<string> NextSentinelAsync(HubTestClient client)
    {
        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be(Sentinel);
        return arguments[0]!.GetValue<string>();
    }
}
