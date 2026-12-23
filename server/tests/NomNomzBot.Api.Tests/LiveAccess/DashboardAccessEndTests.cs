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
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>An open dashboard connection stops getting a channel's pushes when the person loses that channel.</summary>
public sealed class DashboardAccessEndTests : IAsyncLifetime
{
    private const string Sentinel = "Sentinel";

    private LiveAccessHost _live = null!;

    public async Task InitializeAsync() => _live = await LiveAccessHost.StartAsync();

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task A_removed_moderator_gets_nothing_more_of_that_channel_and_keeps_the_other()
    {
        await using HubTestClient client = await JoinedBothAsync();

        await _live.Host.SeedAsync(async db =>
            db.ChannelMemberships.Remove(
                await db
                    .ChannelMemberships.IgnoreQueryFilters()
                    .SingleAsync(m => m.BroadcasterId == LiveAccessHost.OwnerChannel)
            )
        );

        await ShouldLoseOwnerChannelAsync(client);
    }

    [Fact]
    public async Task A_change_made_by_another_process_is_found_by_the_next_sweep()
    {
        await using HubTestClient client = await JoinedBothAsync();

        // A bulk delete raises nothing in this process, as a write by another process would.
        await _live.Host.ReadAsync(db =>
            db.ChannelMemberships.IgnoreQueryFilters()
                .Where(m => m.BroadcasterId == LiveAccessHost.OwnerChannel)
                .ExecuteDeleteAsync()
        );
        _live.Time.Advance(TimeSpan.FromSeconds(15));

        await ShouldLoseOwnerChannelAsync(client);
    }

    [Fact]
    public async Task A_deleted_channel_ends_for_the_connections_that_watched_it()
    {
        await using HubTestClient client = await JoinedBothAsync();

        await _live.Host.SeedAsync(async db =>
        {
            Channel channel = await db.Channels.SingleAsync(c =>
                c.Id == LiveAccessHost.OwnerChannel
            );
            channel.DeletedAt = DateTime.UtcNow;
        });

        await ShouldLoseOwnerChannelAsync(client);
    }

    [Fact]
    public async Task A_right_that_is_taken_away_stops_only_that_kind_of_push()
    {
        await using HubTestClient client = await JoinedBothAsync();

        await _live.Host.SeedAsync(async db =>
        {
            ActionDefinition read = await db.ActionDefinitions.SingleAsync(a =>
                a.ActionKey == "moderation:read"
            );
            db.ChannelActionOverrides.Add(
                new()
                {
                    BroadcasterId = LiveAccessHost.OwnerChannel,
                    ActionDefinitionId = read.Id,
                    OverrideLevel = 40,
                }
            );
        });

        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be("ChannelAccessChanged");
        arguments[0]!["hasAccess"]!.GetValue<bool>().Should().BeTrue();
        string[] kept =
        [
            .. arguments[0]!["eventClasses"]!.AsArray().Select(c => c!.GetValue<string>()),
        ];
        kept.Should().Contain("chat").And.NotContain("moderation");

        await SendToGroupAsync($"channel-{LiveAccessHost.OwnerChannel}:moderation", "removed");
        await SendToGroupAsync($"channel-{LiveAccessHost.OwnerChannel}:chat", "kept");
        (await NextSentinelAsync(client)).Should().Be("kept");
    }

    [Fact]
    public async Task Signing_out_everywhere_closes_the_open_connection()
    {
        await using HubTestClient client = await JoinedBothAsync();

        await using (AsyncServiceScope scope = _live.Host.Services.CreateAsyncScope())
            await scope
                .ServiceProvider.GetRequiredService<ISessionService>()
                .RevokeAllForUserAsync(LiveAccessHost.Moderator, "signed out everywhere");

        await client.ShouldBeClosedByServerAsync();
    }

    private async Task<HubTestClient> JoinedBothAsync()
    {
        HubTestClient client = await _live.DashboardAsync(
            await _live.TokenAsync(LiveAccessHost.Moderator)
        );
        foreach (
            Guid channel in new[] { LiveAccessHost.OwnerChannel, LiveAccessHost.SecondChannel }
        )
        {
            JsonNode joined = (await client.InvokeAsync("JoinChannel", channel.ToString()))!;
            joined["success"]!.GetValue<bool>().Should().BeTrue();
            joined["grantedClasses"]!
                .AsArray()
                .Select(c => c!.GetValue<string>())
                .Should()
                .Contain("chat")
                .And.Contain("moderation");
        }
        return client;
    }

    private async Task ShouldLoseOwnerChannelAsync(HubTestClient client)
    {
        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be("ChannelAccessChanged");
        arguments[0]!["broadcasterId"]!
            .GetValue<string>()
            .Should()
            .Be(LiveAccessHost.OwnerChannel.ToString());
        arguments[0]!["hasAccess"]!.GetValue<bool>().Should().BeFalse();

        await SendToGroupAsync($"channel-{LiveAccessHost.OwnerChannel}", "base");
        await SendToGroupAsync($"channel-{LiveAccessHost.OwnerChannel}:chat", "chat");
        await SendToGroupAsync($"channel-{LiveAccessHost.SecondChannel}:chat", "other");
        (await NextSentinelAsync(client)).Should().Be("other");
    }

    private Task SendToGroupAsync(string group, string marker) =>
        _live
            .Host.Services.GetRequiredService<IHubContext<DashboardHub>>()
            .Clients.Group(group)
            .SendAsync(Sentinel, marker);

    private static async Task<string> NextSentinelAsync(HubTestClient client)
    {
        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be(Sentinel);
        return arguments[0]!.GetValue<string>();
    }
}
