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
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the redirect_uri bug fix end-to-end at the controller seam (deployment-distribution §6): when the
/// dashboard is reached through a Cloudflare tunnel (<c>X-Forwarded-Host: bot-dev.nomercy.tv</c> +
/// <c>X-Forwarded-Proto: https</c>) over a loopback-bound listener, every OAuth flow builds its redirect_uri
/// from the <b>tunnel origin</b>, never the localhost the listener happens to bind — so it matches the URL the
/// credential card tells the owner to register. The auto-set loopback <c>App:BaseUrl</c> must not override the
/// forwarded host. Spotify is covered at the service seam (IntegrationOAuthServiceTests); Twitch + Discord here.
/// </summary>
public sealed class OAuthForwardedOriginTests
{
    private const string TunnelOrigin = "https://bot-dev.nomercy.tv";
    private const string ChannelId = "0192a000-0000-7000-8000-00000000d1c0";

    [Fact]
    public async Task TwitchLogin_BehindTunnel_PassesTunnelOriginToOAuthUrlBuilder()
    {
        IAuthService auth = Substitute.For<IAuthService>();
        ITwitchOAuthStateService state = Substitute.For<ITwitchOAuthStateService>();
        state
            .IssueAsync(Arg.Any<TwitchOAuthFlowState>(), Arg.Any<CancellationToken>())
            .Returns("nonce");
        auth.GetTwitchOAuthUrl(
                Arg.Any<TwitchLoginRole>(),
                "nonce",
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<Guid?>()
            )
            .Returns(Result.Success("https://id.twitch.tv/oauth2/authorize?x=1"));

        AuthController controller = new(
            Substitute.For<IUserService>(),
            auth,
            LoopbackConfig(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            state,
            Substitute.For<ILoginProviderRegistry>(),
            Substitute.For<IUserIdentityService>(),
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<IViewAsScope>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        await controller.StartTwitchOAuth(
            redirect_uri: null,
            client: "web",
            return_to: null,
            return_route: null,
            role: null
        );

        // The base URL the OAuth URL is built from is the tunnel origin — so the resulting Twitch
        // redirect_uri (…/api/v1/auth/twitch/callback) is the domain, exactly what the owner registers.
        await auth.Received(1)
            .GetTwitchOAuthUrl(
                TwitchLoginRole.Broadcaster,
                "nonce",
                TunnelOrigin,
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<Guid?>()
            );
    }

    [Theory]
    [InlineData("integrations", "integrations")]
    [InlineData("song-requests", null)] // hyphen rejected — not in ShellRouteSlug's [a-z0-9] format
    [InlineData("javascript:alert(1)", null)]
    public async Task TwitchLogin_NormalizesReturnRouteToASafeSlugOrDrops(
        string returnRoute,
        string? expected
    )
    {
        IAuthService auth = Substitute.For<IAuthService>();
        ITwitchOAuthStateService state = Substitute.For<ITwitchOAuthStateService>();
        state
            .IssueAsync(Arg.Any<TwitchOAuthFlowState>(), Arg.Any<CancellationToken>())
            .Returns("nonce");
        auth.GetTwitchOAuthUrl(
                Arg.Any<TwitchLoginRole>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<Guid?>()
            )
            .Returns(Result.Success("https://id.twitch.tv/oauth2/authorize?x=1"));

        AuthController controller = new(
            Substitute.For<IUserService>(),
            auth,
            LoopbackConfig(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            state,
            Substitute.For<ILoginProviderRegistry>(),
            Substitute.For<IUserIdentityService>(),
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<IViewAsScope>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        await controller.StartTwitchOAuth(
            redirect_uri: null,
            client: "web",
            return_to: null,
            return_route: returnRoute,
            role: null
        );

        await state
            .Received(1)
            .IssueAsync(
                Arg.Is<TwitchOAuthFlowState>(s => s.ReturnRoute == expected),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task DiscordStart_BehindTunnel_RedirectsWithTunnelRedirectUri()
    {
        (DiscordOAuthController controller, IDiscordOAuthStateService _) = BuildDiscord();

        IActionResult result = await controller.StartDiscordOAuth(
            ChannelId,
            redirect_uri: null,
            default
        );

        RedirectResult redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().StartWith("https://discord.com/api/oauth2/authorize");
        // The bot install requests the guild-install context, so Discord doesn't reject it with
        // "installation type not supported for this application."
        redirect.Url.Should().Contain("integration_type=0");
        // The redirect_uri Discord is told to call back is the tunnel origin, never localhost.
        Uri.UnescapeDataString(redirect.Url)
            .Should()
            .Contain($"redirect_uri={TunnelOrigin}/api/v1/integrations/discord/callback");
        Uri.UnescapeDataString(redirect.Url).Should().NotContain("localhost");
    }

    [Fact]
    public async Task IntegrationsList_BehindTunnel_BuildsOauthUrlFromTunnelOrigin()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        IIntegrationStatusService statuses = Substitute.For<IIntegrationStatusService>();
        statuses
            .GetStatusesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<List<ChannelIntegrationDto>>([
                    new("discord", "Discord", "chat", "desc", false, null),
                ])
            );

        IntegrationsController controller = new(
            db,
            LoopbackConfig(),
            Substitute.For<IDiscordGuildService>(),
            statuses,
            Substitute.For<IChannelSpotifyCredentialsService>(),
            Substitute.For<IIntegrationTokenVault>(),
            Substitute.For<IIntegrationBlastRadiusService>(),
            Substitute.For<IStreamingPlatformService>(),
            Substitute.For<IAuthService>(),
            Substitute.For<IProviderTokenRevocationService>(),
            Substitute.For<IChannelTokenRevocationService>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        IActionResult result = await controller.ListIntegrations(ChannelId, default);

        NomNomzBot.Api.Models.StatusResponseDto<IntegrationsController.IntegrationsResponse> body =
            result
                .Should()
                .BeOfType<OkObjectResult>()
                .Subject.Value.Should()
                .BeOfType<NomNomzBot.Api.Models.StatusResponseDto<IntegrationsController.IntegrationsResponse>>()
                .Subject;
        string? oauthUrl = body.Data!.Integrations.Single(i => i.Id == "discord").OauthUrl;
        oauthUrl.Should().StartWith($"{TunnelOrigin}/api/v1");
        oauthUrl.Should().NotContain("localhost");
    }

    [Fact]
    public async Task IntegrationsList_CustomBot_HasNoBrowserOpenableStartUrl()
    {
        // The own-bot start route needs a Bearer header and returns JSON. A popup cannot send that
        // header, so a URL here makes the dashboard open a page that answers 401.
        ApiTestDbContext db = ApiTestDbContext.New();
        IIntegrationStatusService statuses = Substitute.For<IIntegrationStatusService>();
        statuses
            .GetStatusesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<List<ChannelIntegrationDto>>([
                    new("custom_bot", "Own bot", "chat", "desc", false, null),
                ])
            );

        IntegrationsController controller = new(
            db,
            LoopbackConfig(),
            Substitute.For<IDiscordGuildService>(),
            statuses,
            Substitute.For<IChannelSpotifyCredentialsService>(),
            Substitute.For<IIntegrationTokenVault>(),
            Substitute.For<IIntegrationBlastRadiusService>(),
            Substitute.For<IStreamingPlatformService>(),
            Substitute.For<IAuthService>(),
            Substitute.For<IProviderTokenRevocationService>(),
            Substitute.For<IChannelTokenRevocationService>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        IActionResult result = await controller.ListIntegrations(ChannelId, default);

        NomNomzBot.Api.Models.StatusResponseDto<IntegrationsController.IntegrationsResponse> body =
            result
                .Should()
                .BeOfType<OkObjectResult>()
                .Subject.Value.Should()
                .BeOfType<NomNomzBot.Api.Models.StatusResponseDto<IntegrationsController.IntegrationsResponse>>()
                .Subject;
        body.Data!.Integrations.Single(i => i.Id == "custom_bot").OauthUrl.Should().BeNull();
    }

    [Fact]
    public async Task IntegrationOAuthCallback_BehindTunnel_RelaysThroughTunnelOrigin()
    {
        IIntegrationOAuthService oauth = Substitute.For<IIntegrationOAuthService>();
        oauth
            .HandleCallbackAsync(
                "spotify",
                Arg.Any<OAuthCallbackParams>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(new OAuthCallbackResultDto("spotify", "acct", [], "/integrations"))
            );

        IntegrationOAuthController controller = new(
            oauth,
            LoopbackConfig(),
            Substitute.For<IStreamingPlatformService>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        IActionResult result = await controller.Callback(
            "spotify",
            code: "abc",
            state: "xyz",
            error: null,
            errorDescription: null,
            default
        );

        RedirectResult redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().StartWith($"{TunnelOrigin}/oauth-relay");
        redirect.Url.Should().NotContain("localhost");

        // The service is told the same tunnel origin, so a callback with no recorded ReturnUrl still
        // falls back to it instead of the configured (loopback) App:BaseUrl.
        await oauth
            .Received(1)
            .HandleCallbackAsync(
                "spotify",
                Arg.Any<OAuthCallbackParams>(),
                TunnelOrigin,
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("bot", true, "/oauth-relay?bot_connected=true")]
    [InlineData("bot", false, "/oauth-relay?error=Wrong%20account.&error_code=VALIDATION_FAILED")]
    [InlineData("channel_bot", true, "/oauth-relay?custom_bot_connected=true")]
    [InlineData(
        "channel_bot",
        false,
        "/oauth-relay?error=Wrong%20account.&error_code=VALIDATION_FAILED"
    )]
    public async Task BotSignIn_EndsOnTheRelayPage_AlsoWhenItFails(
        string flow,
        bool succeeds,
        string expected
    )
    {
        Result<BotStatusDto> outcome = succeeds switch
        {
            true => Result.Success(new BotStatusDto(true, "bot", "Bot", null)),
            false => Result.Failure<BotStatusDto>("Wrong account.", "VALIDATION_FAILED"),
        };
        IAuthService auth = Substitute.For<IAuthService>();
        auth.HandleTwitchBotCallbackAsync(Arg.Any<OAuthCallbackDto>(), Arg.Any<CancellationToken>())
            .Returns(outcome);
        auth.HandleTwitchChannelBotCallbackAsync(
                Guid.Parse(ChannelId),
                Arg.Any<OAuthCallbackDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(outcome);
        ITwitchOAuthStateService state = Substitute.For<ITwitchOAuthStateService>();
        state
            .ConsumeAsync("nonce", Arg.Any<CancellationToken>())
            .Returns(new TwitchOAuthFlowState(flow, ChannelId: ChannelId));

        AuthController controller = new(
            Substitute.For<IUserService>(),
            auth,
            LoopbackConfig(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            state,
            Substitute.For<ILoginProviderRegistry>(),
            Substitute.For<IUserIdentityService>(),
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<IViewAsScope>()
        )
        {
            ControllerContext = ForwardedContext(),
        };

        IActionResult result = await controller.HandleTwitchCallback(
            "code",
            "nonce",
            Substitute.For<IInviteCodeService>(),
            Substitute.For<IIdentityJoinService>(),
            default
        );

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be(TunnelOrigin + expected);
    }

    [Theory]
    [InlineData("?code=abc&state=nonce", "abc")]
    [InlineData("?error=access_denied&state=nonce", null)]
    public async Task KickCallback_HandsAWaitingConnectToTheConnectCallback(
        string query,
        string? code
    )
    {
        IIntegrationOAuthService connects = Substitute.For<IIntegrationOAuthService>();
        connects.PendingProviderAsync("nonce", Arg.Any<CancellationToken>()).Returns("kick_bot");
        ITwitchOAuthStateService state = Substitute.For<ITwitchOAuthStateService>();
        ControllerContext context = ForwardedContext();
        context.HttpContext.Request.QueryString = new(query);

        AuthController controller = new(
            Substitute.For<IUserService>(),
            Substitute.For<IAuthService>(),
            LoopbackConfig(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            state,
            Substitute.For<ILoginProviderRegistry>(),
            Substitute.For<IUserIdentityService>(),
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<IViewAsScope>()
        )
        {
            ControllerContext = context,
        };

        IActionResult result = await controller.HandleExternalCallback(
            "kick",
            code,
            "nonce",
            connects,
            Substitute.For<IIdentityJoinService>(),
            default
        );

        result
            .Should()
            .BeOfType<LocalRedirectResult>()
            .Which.Url.Should()
            .Be($"/api/v1/integrations/kick_bot/callback{query}");
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    /// <summary>Config where App:BaseUrl is the auto-set loopback default — the value ListenPortBootstrap writes.</summary>
    private static IConfiguration LoopbackConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["App:BaseUrl"] = "http://localhost:5080" }
            )
            .Build();

    /// <summary>A request that arrived through the tunnel: loopback-bound listener, but the proxy forwarded the public host + https.</summary>
    private static ControllerContext ForwardedContext()
    {
        DefaultHttpContext http = new();
        http.Request.Scheme = "http";
        http.Request.Host = new("localhost", 5080);
        http.Request.Headers["X-Forwarded-Host"] = "bot-dev.nomercy.tv";
        http.Request.Headers["X-Forwarded-Proto"] = "https";
        return new() { HttpContext = http };
    }

    private static (
        DiscordOAuthController Controller,
        IDiscordOAuthStateService State
    ) BuildDiscord()
    {
        ISystemCredentialsProvider credentials = Substitute.For<ISystemCredentialsProvider>();
        credentials
            .GetClientIdAsync("discord", Arg.Any<CancellationToken>())
            .Returns("discord-client");

        IDiscordOAuthStateService state = Substitute.For<IDiscordOAuthStateService>();
        state
            .IssueAsync(Arg.Any<DiscordOAuthFlowState>(), Arg.Any<CancellationToken>())
            .Returns("nonce");

        DiscordOAuthController controller = new(
            credentials,
            LoopbackConfig(),
            new SingleClientFactory(new OkHandler()),
            NullLogger<DiscordOAuthController>.Instance,
            TimeProvider.System,
            state,
            Substitute.For<IDiscordGuildService>()
        )
        {
            ControllerContext = ForwardedContext(),
        };
        return (controller, state);
    }

    private sealed class OkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json"),
                }
            );
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
