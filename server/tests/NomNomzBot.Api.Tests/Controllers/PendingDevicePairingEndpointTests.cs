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
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.AutomationApi.Events;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The broadcaster sees which device asks for access and what it may do before they approve it. Runs the real
/// sign-in, the real action gate with the seeded floors, the real pairing service and a real attempt counter.
/// </summary>
public sealed class PendingDevicePairingEndpointTests : IAsyncLifetime
{
    private const string BackendUrl = "https://bot.example";
    private const string PendingRoute = "pending";
    private const string ApproveRoute = "approve";
    private const int AttemptsPerMinute = 5;

    private static readonly Guid Owner = Guid.Parse("0192b200-0000-7000-8000-000000000a01");
    private static readonly Guid Editor = Guid.Parse("0192b200-0000-7000-8000-000000000b01");
    private static readonly Guid ChannelId = Guid.Parse("0192b200-0000-7000-8000-000000000a02");

    private ActAsTestHost _host = null!;

    public async Task InitializeAsync()
    {
        _host = await ActAsTestHost.StartAsync(
            Guid.Empty,
            services =>
            {
                services.AddSingleton<
                    IRateLimiterPartitionStore,
                    InMemoryRateLimiterPartitionStore
                >();
                services.AddSingleton<IAutomationEventRegistry>(new AutomationEventRegistry([]));
                services.AddScoped<AutomationStepAccess>();
                services.AddScoped<IAutomationApiTokenService, AutomationApiTokenService>();
            }
        );
        await _host.SeedAsync(SeedAsync);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Reading_a_code_shows_the_device_and_its_actions_and_gives_no_secret()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke", "chat"]);

        HttpResponseMessage response = await PostAsync(Owner, PendingRoute, pairing.UserCode);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        JsonNode data = JsonNode.Parse(body)!["data"]!;
        data["deviceKind"]!.GetValue<string>().Should().Be("My tool");
        data["deviceName"]!.GetValue<string>().Should().Be("Desk");
        ScopesOf(data).Should().Equal("invoke", "chat");
        data["expiresAt"]!.GetValue<DateTime>().Should().Be(pairing.ExpiresAt);
        body.Should().NotContain(pairing.DeviceCode).And.NotContain(BackendUrl);
    }

    [Fact]
    public async Task Reading_a_code_neither_approves_nor_uses_it_up()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke"]);

        await PostAsync(Owner, PendingRoute, pairing.UserCode);
        HttpResponseMessage secondLook = await PostAsync(Owner, PendingRoute, pairing.UserCode);

        secondLook.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PollStatusAsync(pairing.DeviceCode)).Should().Be("pending");
        HttpResponseMessage approval = await PostAsync(Owner, ApproveRoute, pairing.UserCode);
        approval.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PollStatusAsync(pairing.DeviceCode)).Should().Be("approved");
    }

    [Fact]
    public async Task An_unknown_code_and_an_approved_code_get_the_refusal_approve_gives()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke"]);
        await PostAsync(Owner, ApproveRoute, pairing.UserCode);

        HttpResponseMessage unknown = await PostAsync(Owner, PendingRoute, "WRONGCOD");
        HttpResponseMessage approved = await PostAsync(Owner, PendingRoute, pairing.UserCode);
        HttpResponseMessage approveRefusal = await PostAsync(Owner, ApproveRoute, "WRONGCOD");

        approveRefusal.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknown.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        approved.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        string refusal = await MessageOfAsync(approveRefusal);
        refusal.Should().Contain("Invalid or expired pairing code");
        (await MessageOfAsync(unknown)).Should().Be(refusal);
        (await MessageOfAsync(approved)).Should().Be(refusal);
    }

    [Fact]
    public async Task Guessing_codes_hits_the_limit_and_leaves_the_approve_attempts_alone()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke"]);
        for (int attempt = 0; attempt < AttemptsPerMinute; attempt++)
        {
            HttpResponseMessage guess = await PostAsync(Owner, PendingRoute, "WRONGCOD");
            guess.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        HttpResponseMessage overLimit = await PostAsync(Owner, PendingRoute, pairing.UserCode);

        overLimit.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        HttpResponseMessage approval = await PostAsync(Owner, ApproveRoute, pairing.UserCode);
        approval.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_editor_may_not_read_a_pending_code()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke", "chat"]);

        HttpResponseMessage response = await PostAsync(Editor, PendingRoute, pairing.UserCode);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["action"]!.GetValue<string>().Should().Be("automation:tokens:write");
        body["data"].Should().BeNull();
    }

    [Fact]
    public async Task Approve_refuses_when_the_shown_actions_are_not_the_pending_ones()
    {
        DeviceInitDto pairing = await StartPairingAsync(["invoke", "chat"]);

        HttpResponseMessage refused = await PostAsync(
            Owner,
            ApproveRoute,
            pairing.UserCode,
            ["invoke"]
        );

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await PollStatusAsync(pairing.DeviceCode)).Should().Be("pending");

        HttpResponseMessage approval = await PostAsync(
            Owner,
            ApproveRoute,
            pairing.UserCode,
            ["chat", "invoke"]
        );

        approval.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PollStatusAsync(pairing.DeviceCode)).Should().Be("approved");
    }

    private async Task<DeviceInitDto> StartPairingAsync(IReadOnlyList<string> scopes)
    {
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        Result<DeviceInitDto> pairing = await scope
            .ServiceProvider.GetRequiredService<IAutomationPairingService>()
            .InitDeviceAsync(new() { Kind = "My tool", Name = "Desk" }, BackendUrl, scopes);
        return pairing.Value;
    }

    private async Task<string> PollStatusAsync(string deviceCode)
    {
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        Result<DevicePollDto> poll = await scope
            .ServiceProvider.GetRequiredService<IAutomationPairingService>()
            .PollDeviceAsync(deviceCode);
        return poll.Value.Status;
    }

    private async Task<HttpResponseMessage> PostAsync(
        Guid caller,
        string route,
        string userCode,
        IReadOnlyList<string>? shownScopes = null
    )
    {
        string token = (await _host.LoginAsync(caller, ChannelId)).AccessToken;
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"/api/v1/automation/pair/device/{route}?channelId={ChannelId}"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { userCode, shownScopes });
        return await _host.Client.SendAsync(request);
    }

    private static List<string> ScopesOf(JsonNode data) =>
        [.. data["scopes"]!.AsArray().Select(scope => scope!.GetValue<string>())];

    private static async Task<string> MessageOfAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!["message"]!.GetValue<string>();

    private static async Task SeedAsync(AppDbContext db)
    {
        db.Users.AddRange(User(Owner, "owner_one"), User(Editor, "editor_one"));
        db.Channels.Add(
            new()
            {
                Id = ChannelId,
                OwnerUserId = Owner,
                Name = "owner_one",
                NameNormalized = "owner_one",
                TwitchChannelId = ChannelId.ToString("N")[^10..],
                ExternalChannelId = ChannelId.ToString("N")[^12..],
                IsOnboarded = true,
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = ChannelId,
                UserId = Editor,
                ManagementRole = ManagementRole.Editor,
                LevelValue = 30,
                Source = MembershipSource.TwitchBadge,
                GrantedAt = DateTime.UtcNow,
            }
        );
        await new ActionDefinitionSeeder(db).SeedAsync();
    }

    private static User User(Guid id, string username) =>
        new()
        {
            Id = id,
            TwitchUserId = id.ToString("N")[^10..],
            Username = username,
            UsernameNormalized = username,
            DisplayName = username,
            Color = "#1E90FF",
        };
}
