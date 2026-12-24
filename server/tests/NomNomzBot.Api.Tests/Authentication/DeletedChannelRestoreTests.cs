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

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Api.Tests.Authentication;

/// <summary>
/// Only the owner brings a deleted channel back, through the one route that still finds it. To everyone else,
/// and on every other route, the channel answers exactly like a channel that does not exist.
/// </summary>
public sealed class DeletedChannelRestoreTests : IAsyncLifetime
{
    private static readonly Guid Admin = Guid.Parse("0192b000-0000-7000-8000-000000000b01");
    private static readonly Guid Owner = Guid.Parse("0192b000-0000-7000-8000-000000000b02");
    private static readonly Guid Moderator = Guid.Parse("0192b000-0000-7000-8000-000000000b03");
    private static readonly Guid Stranger = Guid.Parse("0192b000-0000-7000-8000-000000000b04");
    private static readonly Guid Deleted = Guid.Parse("0192b000-0000-7000-8000-000000000b05");
    private static readonly Guid Unknown = Guid.Parse("0192b000-0000-7000-8000-000000000b06");

    private ActAsTestHost _host = null!;

    public async Task InitializeAsync()
    {
        _host = await ActAsTestHost.StartAsync(Admin);
        await _host.SeedAsync(SeedAsync);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_owner_with_only_a_deleted_channel_is_offered_it_after_sign_in_and_restores_it()
    {
        string token = (await _host.LoginAsync(Owner, Deleted)).AccessToken;

        JsonArray offered = await RowsAsync(token, "/api/v1/channels?deleted=true");
        (await RowsAsync(token, "/api/v1/channels")).Should().BeEmpty();
        offered.Should().ContainSingle();
        string channelId = offered[0]!["id"]!.GetValue<string>();

        (HttpStatusCode status, string body) = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/channels/{channelId}/restore"
        );

        status.Should().Be(HttpStatusCode.OK, body);
        Channel channel = await ReadChannelAsync();
        channel.DeletedAt.Should().BeNull();
        channel.Enabled.Should().BeTrue();
        (await RowsAsync(token, "/api/v1/channels")).Should().ContainSingle();
        (await RowsAsync(token, "/api/v1/channels?deleted=true")).Should().BeEmpty();
    }

    [Fact]
    public async Task A_moderator_and_a_stranger_get_the_answer_of_an_unknown_channel()
    {
        Guid[] callers = [Moderator, Stranger];
        foreach (Guid caller in callers)
        {
            string token = (await _host.LoginAsync(caller, null)).AccessToken;

            (HttpStatusCode, string) unknown = await RestoreAsync(token, Unknown);
            (HttpStatusCode, string) deleted = await RestoreAsync(token, Deleted);

            deleted.Should().Be(unknown);
            deleted.Item1.Should().Be(HttpStatusCode.Forbidden);
        }

        (await ReadChannelAsync()).DeletedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/delete-preview")]
    [InlineData("POST", "/join")]
    [InlineData("DELETE", "")]
    public async Task Every_other_route_still_refuses_the_owner(string method, string path)
    {
        string token = (await _host.LoginAsync(Owner, Deleted)).AccessToken;

        (HttpStatusCode status, _) = await SendAsync(
            token,
            new(method),
            $"/api/v1/channels/{Deleted}{path}"
        );

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_owner_cannot_restore_after_the_window()
    {
        await _host.SeedAsync(async db =>
        {
            Channel channel = await db
                .Channels.IgnoreQueryFilters()
                .SingleAsync(c => c.Id == Deleted);
            channel.DeletedAt = DateTime.UtcNow.AddDays(-31);
        });
        string token = (await _host.LoginAsync(Owner, Deleted)).AccessToken;

        (HttpStatusCode status, _) = await RestoreAsync(token, Deleted);

        ((int)status).Should().BeInRange(400, 499);
        (await ReadChannelAsync()).DeletedAt.Should().NotBeNull();
    }

    private Task<(HttpStatusCode, string)> RestoreAsync(string token, Guid channelId) =>
        SendAsync(token, HttpMethod.Post, $"/api/v1/channels/{channelId}/restore");

    private async Task<JsonArray> RowsAsync(string token, string path)
    {
        (HttpStatusCode status, string body) = await SendAsync(token, HttpMethod.Get, path);
        status.Should().Be(HttpStatusCode.OK, body);
        return JsonNode.Parse(body)!["data"]!.AsArray();
    }

    private async Task<(HttpStatusCode, string)> SendAsync(
        string token,
        HttpMethod method,
        string path
    )
    {
        using HttpRequestMessage request = new(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response = await _host.Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<Channel> ReadChannelAsync() =>
        _host.ReadAsync(db =>
            db.Channels.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == Deleted)
        );

    private static Task SeedAsync(AppDbContext db)
    {
        db.Users.AddRange(
            NewUser(Admin, "admin"),
            NewUser(Owner, "owner"),
            NewUser(Moderator, "moderator"),
            NewUser(Stranger, "stranger")
        );
        db.Channels.Add(
            new()
            {
                Id = Deleted,
                OwnerUserId = Owner,
                Name = "owner",
                NameNormalized = "owner",
                TwitchChannelId = "tw-owner",
                ExternalChannelId = "tw-owner",
                IsOnboarded = true,
                Enabled = false,
                DeletedAt = DateTime.UtcNow.AddDays(-1),
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Deleted,
                UserId = Moderator,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = 10,
                Source = MembershipSource.TwitchBadge,
                GrantedAt = DateTime.UtcNow,
            }
        );
        return Task.CompletedTask;
    }

    private static User NewUser(Guid id, string name) =>
        new()
        {
            Id = id,
            TwitchUserId = $"tw-{name}",
            Username = name,
            UsernameNormalized = name,
            DisplayName = name,
        };
}
