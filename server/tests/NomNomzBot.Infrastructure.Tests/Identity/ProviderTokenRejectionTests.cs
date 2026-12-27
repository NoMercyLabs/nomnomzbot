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
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the Kick and YouTube API clients hand a 401 or a bad-token 403 to the token vault, like Twitch and
/// Spotify do: the connection flips to needs_reauth and the owner gets one prompt. A quota or rate-limit 403
/// changes nothing. The vault is the real one over the real crypto stack.
/// </summary>
public sealed class ProviderTokenRejectionTests
{
    private const string KickToken = "kick-access-token";
    internal const string YouTubeToken = "youtube-access-token";

    internal sealed record Rig(
        AuthDbContext Db,
        RecordingEventBus Bus,
        ProviderTokenRejections Rejections,
        Guid ConnectionId
    );

    internal static async Task<Rig> BuildAsync(string provider, string token)
    {
        (IntegrationTokenVault vault, AuthDbContext db, RecordingEventBus bus) =
            IntegrationTokenVaultTests.Build();
        Guid connectionId = (
            await vault.UpsertConnectionAsync(
                new(
                    Guid.Parse("0192a000-0000-7000-8000-0000000000d5"),
                    provider,
                    "account-1",
                    "streamer",
                    [],
                    ClientId: "client-abc",
                    IsByok: false,
                    ConnectedByUserId: null,
                    SettingsJson: null
                )
            )
        )
            .Value
            .Id;

        ServiceCollection services = new();
        services.AddSingleton<IIntegrationTokenVault>(vault);
        ProviderTokenRejections rejections = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ProviderTokenRejections>.Instance
        );
        rejections.Remember(token, connectionId);
        return new(db, bus, rejections, connectionId);
    }

    private static IHttpClientFactory FactoryFor(string name, HttpStatusCode status, string body)
    {
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(name).Returns(new HttpClient(new FixedHandler(status, body)));
        return factory;
    }

    internal static async Task<IntegrationConnection> StoredAsync(Rig rig) =>
        await rig.Db.IntegrationConnections.AsNoTracking().SingleAsync();

    [Fact]
    public async Task Kick_401_FlipsTheConnectionToNeedsReauth_AndPromptsOnce()
    {
        Rig rig = await BuildAsync(AuthEnums.IntegrationProvider.Kick, KickToken);
        KickApiClient client = new(
            FactoryFor("kick", HttpStatusCode.Unauthorized, """{"message":"Unauthorized"}"""),
            NullLogger<KickApiClient>.Instance,
            rig.Rejections
        );

        await client.SendMessageAsync(KickToken, 12345, KickChatSender.Account, "hello");
        await client.SendMessageAsync(KickToken, 12345, KickChatSender.Account, "hello again");

        (await StoredAsync(rig)).Status.Should().Be(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>()
            .Single()
            .ConnectionId.Should()
            .Be(rig.ConnectionId);
    }

    [Fact]
    public async Task Kick_403ThatIsARateLimit_ChangesNothing()
    {
        Rig rig = await BuildAsync(AuthEnums.IntegrationProvider.Kick, KickToken);
        KickApiClient client = new(
            FactoryFor("kick", HttpStatusCode.Forbidden, """{"message":"rate limit exceeded"}"""),
            NullLogger<KickApiClient>.Instance,
            rig.Rejections
        );

        await client.SendMessageAsync(KickToken, 12345, KickChatSender.Account, "hello");

        (await StoredAsync(rig)).Status.Should().NotBe(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task YouTube_401_FlipsTheConnectionToNeedsReauth_AndPromptsOnce()
    {
        Rig rig = await BuildAsync(AuthEnums.IntegrationProvider.YouTube, YouTubeToken);
        YouTubeLiveChatClient client = new(
            FactoryFor("youtube", HttpStatusCode.Unauthorized, """{"error":{"code":401}}"""),
            Substitute.For<IYouTubeQuotaBudget>(),
            NullLogger<YouTubeLiveChatClient>.Instance,
            rig.Rejections
        );

        await client.SendMessageAsync(YouTubeToken, "chat-1", "hello");
        await client.SendMessageAsync(YouTubeToken, "chat-1", "hello again");

        (await StoredAsync(rig)).Status.Should().Be(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>()
            .Single()
            .ConnectionId.Should()
            .Be(rig.ConnectionId);
    }

    [Fact]
    public async Task YouTube_403ThatIsAQuota_ChangesNothing()
    {
        Rig rig = await BuildAsync(AuthEnums.IntegrationProvider.YouTube, YouTubeToken);
        YouTubeLiveChatClient client = new(
            FactoryFor(
                "youtube",
                HttpStatusCode.Forbidden,
                """{"error":{"errors":[{"reason":"quotaExceeded"}]}}"""
            ),
            Substitute.For<IYouTubeQuotaBudget>(),
            NullLogger<YouTubeLiveChatClient>.Instance,
            rig.Rejections
        );

        Result sent = await client.SendMessageAsync(YouTubeToken, "chat-1", "hello");

        sent.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        (await StoredAsync(rig)).Status.Should().NotBe(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task ATokenTheTokenProviderNeverHandedOut_ReportsNothing()
    {
        Rig rig = await BuildAsync(AuthEnums.IntegrationProvider.Kick, KickToken);
        KickApiClient client = new(
            FactoryFor("kick", HttpStatusCode.Unauthorized, "{}"),
            NullLogger<KickApiClient>.Instance,
            rig.Rejections
        );

        await client.SendMessageAsync("some-other-token", 12345, KickChatSender.Account, "hello");

        (await StoredAsync(rig)).Status.Should().NotBe(AuthEnums.IntegrationStatus.NeedsReauth);
    }

    private sealed class FixedHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(status)
                {
                    Content = new StringContent(
                        body,
                        System.Text.Encoding.UTF8,
                        "application/json"
                    ),
                }
            );
    }
}
