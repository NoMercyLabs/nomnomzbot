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
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the audited onboarding-repair fix in <see cref="AuthService.HandleTwitchCallbackAsync"/>: a streamer
/// re-authenticating against an EXISTING (already-onboarded) channel now re-publishes
/// <see cref="ChannelOnboardedEvent"/> on every successful login — not just the very first one. Before this
/// fix, the event was gated behind an <c>isNewChannel</c> flag that never re-fired for a returning streamer, so
/// their onboarding seed handlers (rewards, mods, subs, bans, event responses, …) could only repair via a full
/// server restart (<c>OnboardedChannelSeedBackfillService</c>). The handlers are documented idempotent, so
/// re-firing on every login is a safe repair path, proven here by driving the real callback twice and checking
/// no duplicate <c>Channel</c> row is ever created alongside the repeated publish.
/// </summary>
public sealed class AuthServiceReAuthOnboardingRepublishTests
{
    private const string TwitchUserId = "tw-100";

    [Fact]
    public async Task ReAuth_of_an_existing_channel_republishes_ChannelOnboardedEvent()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid ownerId = Guid.Parse("0192a000-0000-7000-8000-00000000e001");
        Guid channelId = Guid.Parse("0192a000-0000-7000-8000-00000000e002");

        db.Users.Add(
            new()
            {
                Id = ownerId,
                TwitchUserId = TwitchUserId,
                Username = "stoney",
                UsernameNormalized = "stoney",
                DisplayName = "Stoney",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = ownerId,
                TwitchChannelId = TwitchUserId,
                Name = "stoney",
                NameNormalized = "stoney",
                IsOnboarded = true,
            }
        );
        await db.SaveChangesAsync();

        RecordingEventBus bus = new();
        AuthService service = Build(db, bus);
        OAuthCallbackDto callback = new() { Code = "auth-code" };
        AuthContextDto context = new("web", "127.0.0.1", "test-agent");

        // First re-auth of the already-onboarded channel.
        Result<AuthResultDto> first = await service.HandleTwitchCallbackAsync(callback, context);
        first.IsSuccess.Should().BeTrue();

        // Second, independent re-auth (e.g. the streamer logs in again later).
        Result<AuthResultDto> second = await service.HandleTwitchCallbackAsync(callback, context);
        second.IsSuccess.Should().BeTrue();

        List<ChannelOnboardedEvent> published = [.. bus.Published.OfType<ChannelOnboardedEvent>()];

        // The repair guarantee: BOTH logins re-published the event for the SAME existing channel — not just
        // the first (which the old isNewChannel-gated code would have skipped entirely, since the channel
        // already existed before either call).
        published.Should().HaveCount(2);
        published.Should().OnlyContain(e => e.BroadcasterId == channelId);
        published.Should().OnlyContain(e => e.TwitchChannelId == TwitchUserId);

        // Re-auth is a repair, never a duplicate-creation path — still exactly one Channel row.
        (await db.Channels.CountAsync())
            .Should()
            .Be(1);
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    /// <summary>Shared with <see cref="AuthServiceLoginDoesNotBlockOnOnboardingTests"/>, which needs the
    /// same fully-wired AuthService but a different bus — hence <see cref="IEventBus"/>, not the recorder.</summary>
    /// <summary>A vault fake that accepts every connect and token store.</summary>
    internal static IIntegrationTokenVault NewVault()
    {
        IIntegrationTokenVault vault = Substitute.For<IIntegrationTokenVault>();
        vault
            .UpsertConnectionAsync(Arg.Any<UpsertConnectionDto>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new IntegrationConnectionDto(
                        Guid.NewGuid(),
                        null,
                        "twitch",
                        TwitchUserId,
                        "stoney",
                        "connected",
                        ["user:read:email"],
                        false,
                        DateTime.UtcNow,
                        null,
                        0
                    )
                )
            );
        vault
            .StoreTokensAsync(
                Arg.Any<Guid>(),
                Arg.Any<StoreTokensDto>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        return vault;
    }

    internal static AuthService Build(
        IApplicationDbContext db,
        IEventBus bus,
        IIntegrationTokenVault? vault = null,
        ISessionService? sessionsOverride = null,
        ITwitchAuthService? twitchAuthOverride = null,
        DeploymentMode mode = DeploymentMode.SelfHostFull,
        string signedInTwitchId = TwitchUserId
    )
    {
        vault ??= NewVault();
        ISystemCredentialsProvider credentials = Substitute.For<ISystemCredentialsProvider>();
        credentials
            .GetClientIdAsync("twitch", Arg.Any<CancellationToken>())
            .Returns("public-client-id");
        credentials
            .GetAsync("twitch", Arg.Any<CancellationToken>())
            .Returns(new SystemAppCredentials("public-client-id", "client-secret"));

        ITwitchAuthService twitchAuth = Substitute.For<ITwitchAuthService>();
        twitchAuth
            .ExchangeCodeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                new TokenResult(
                    "access-token",
                    "refresh-token",
                    DateTime.UtcNow.AddHours(4),
                    ["user:read:email"]
                )
            );

        ISessionService sessions = Substitute.For<ISessionService>();
        sessions
            .CreateSessionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid?>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new SessionTokensDto(
                        "session-jwt",
                        "raw-refresh-token",
                        DateTime.UtcNow.AddHours(1),
                        DateTime.UtcNow.AddDays(30),
                        Guid.NewGuid()
                    )
                )
            );

        IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory
            .CreateClient(Arg.Any<string>())
            .Returns(_ => new(new FakeTwitchHelixHandler(signedInTwitchId)));

        IConfiguration config = new ConfigurationBuilder().Build();

        return new(
            db,
            twitchAuthOverride ?? twitchAuth,
            Substitute.For<ITwitchDeviceCodeService>(),
            vault,
            sessionsOverride ?? sessions,
            Substitute.For<ISessionRevocationService>(),
            bus,
            credentials,
            httpClientFactory,
            config,
            new(mode),
            TimeProvider.System,
            new(),
            Substitute.For<IPlatformOwnerPrincipalMinter>(),
            Substitute.For<IBillingTierService>(),
            NullLogger<AuthService>.Instance
        );
    }

    /// <summary>Answers the two Helix reads <c>EstablishStreamerSessionAsync</c> makes: the user lookup (used
    /// to resolve the logged-in Twitch identity) and the best-effort chat-color fetch (empty — ignored).</summary>
    private sealed class FakeTwitchHelixHandler(string signedInTwitchId) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri?.AbsolutePath ?? "";

            if (path == "/helix/users")
            {
                HttpResponseMessage response = new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(
                        new
                        {
                            data = new[]
                            {
                                new
                                {
                                    id = signedInTwitchId,
                                    login = signedInTwitchId switch
                                    {
                                        TwitchUserId => "stoney",
                                        _ => signedInTwitchId,
                                    },
                                    display_name = "Stoney",
                                    profile_image_url = (string?)null,
                                    broadcaster_type = "affiliate",
                                    type = "",
                                    created_at = new DateTime(
                                        2020,
                                        1,
                                        1,
                                        0,
                                        0,
                                        0,
                                        DateTimeKind.Utc
                                    ),
                                },
                            },
                        }
                    ),
                };
                return Task.FromResult(response);
            }

            if (path == "/helix/chat/color")
            {
                HttpResponseMessage response = new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { data = Array.Empty<object>() }),
                };
                return Task.FromResult(response);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
