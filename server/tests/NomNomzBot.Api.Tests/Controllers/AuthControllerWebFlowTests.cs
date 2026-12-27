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

using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the served-web streamer-login completion (KMP onboarding gap 4): when the user flow started with
/// <c>client=web</c>, the Twitch callback returns a <b>302 to the served origin</b> carrying the access token in
/// the URL <c>#fragment</c> and the refresh token in an <c>HttpOnly</c>+<c>Secure</c>+<c>SameSite=Lax</c> cookie
/// — never a JSON body (a full-page redirect cannot read one). The default (non-web) caller still gets the
/// JSON token shape, so existing callback behavior is unchanged. Logout completes the custody lifecycle by
/// <b>clearing</b> that cookie, so a browser can't silently re-authenticate via <c>/refresh</c> after signing out.
/// </summary>
public sealed class AuthControllerWebFlowTests
{
    private static readonly DateTime ExpiresAt = DateTime.UtcNow.AddHours(1);

    [Fact]
    public async Task WebCallback_Returns302_WithAccessTokenFragment_AndHttpOnlyRefreshCookie()
    {
        (AuthController controller, IAuthService auth, ITwitchOAuthStateService state) = Build();
        state
            .ConsumeAsync("nonce", Arg.Any<CancellationToken>())
            .Returns(new TwitchOAuthFlowState("user", RedirectUri: null, Client: "web"));
        auth.HandleTwitchCallbackAsync(
                Arg.Any<OAuthCallbackDto>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Auth("acc-tok", "ref-tok")));

        IActionResult result = await controller.HandleTwitchCallback(
            "code",
            "nonce",
            Substitute.For<IInviteCodeService>(),
            Substitute.For<IIdentityJoinService>(),
            default
        );

        // Full-page redirect back to the served origin with the access token in the fragment. Defaults to
        // /app, never "/": the refresh cookie's Path scoping means "/" always looks logged-out right after
        // this redirect (see SetSessionMarkerCookie's doc comment for the full mechanism).
        RedirectResult redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().StartWith("https://dash.example.test/app#access_token=");
        redirect.Url.Should().Contain("access_token=acc-tok");
        redirect.Url.Should().Contain("expires_in=");
        // The refresh token never rides in the URL.
        redirect.Url.Should().NotContain("ref-tok");

        // The refresh token is set as a hardened cookie the SPA's JS cannot read.
        string setCookie = controller.Response.Headers["Set-Cookie"].ToString().ToLowerInvariant();
        setCookie.Should().Contain("nnz_refresh_token=ref-tok");
        setCookie.Should().Contain("httponly");
        setCookie.Should().Contain("secure");
        setCookie.Should().Contain("samesite=lax");
        // A second, valueless marker cookie scoped Path=/ rides alongside it (S098c follow-up, 2026-09-10):
        // the refresh cookie's own Path=/api/v1/auth means the root route can never see IT to tell a returning
        // signed-in visitor apart from an anonymous one — this one exists purely so that check can work.
        setCookie.Should().Contain("nnz_session=1");
    }

    [Fact]
    public async Task WebCallback_WithReturnRoute_EchoesItIntoTheFragment()
    {
        (AuthController controller, IAuthService auth, ITwitchOAuthStateService state) = Build();
        state
            .ConsumeAsync("nonce", Arg.Any<CancellationToken>())
            .Returns(
                new TwitchOAuthFlowState(
                    "user",
                    RedirectUri: null,
                    Client: "web",
                    ReturnRoute: "integrations"
                )
            );
        auth.HandleTwitchCallbackAsync(
                Arg.Any<OAuthCallbackDto>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Auth("acc-tok", "ref-tok")));

        IActionResult result = await controller.HandleTwitchCallback(
            "code",
            "nonce",
            Substitute.For<IInviteCodeService>(),
            Substitute.For<IIdentityJoinService>(),
            default
        );

        RedirectResult redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().Contain("&return_route=integrations");
    }

    [Fact]
    public async Task MobileDeepLinkCallback_ReturnsTokensInBody_NothingSensitiveInUrl()
    {
        // S098c: a mobile redirect_uri used to carry both tokens as deep-link query params — a deep-link URI
        // is logged by the OS activity manager and can leak via referrers/history. Mobile is a native client:
        // it must read its (usable, real) refresh token from the JSON body, exactly like any other native
        // caller, with no token of any kind appearing in a URL.
        (AuthController controller, IAuthService auth, ITwitchOAuthStateService state) = Build();
        state
            .ConsumeAsync("nonce", Arg.Any<CancellationToken>())
            .Returns(new TwitchOAuthFlowState("user", RedirectUri: "myapp://oauth-callback"));
        auth.HandleTwitchCallbackAsync(
                Arg.Any<OAuthCallbackDto>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Auth("mobile-acc-tok", "mobile-ref-tok")));

        IActionResult result = await controller.HandleTwitchCallback(
            "code",
            "nonce",
            Substitute.For<IInviteCodeService>(),
            Substitute.For<IIdentityJoinService>(),
            default
        );

        // No redirect at all for the mobile path any more — the deep-link URI carried no body, so it could
        // never carry the refresh token safely. The app reads the JSON response of this very call instead.
        result.Should().NotBeOfType<RedirectResult>();
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<object> status = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Subject;
        string body = System.Text.Json.JsonSerializer.Serialize(status.Data);
        body.Should().Contain("mobile-acc-tok");
        body.Should().Contain("mobile-ref-tok");

        // No cookie either — cookie custody is the served-web mechanism only.
        controller.Response.Headers["Set-Cookie"].ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task NonWebCallback_StillReturnsJsonTokenShape()
    {
        (AuthController controller, IAuthService auth, ITwitchOAuthStateService state) = Build();
        // No client class → the default web-SPA-less JSON contract (existing behavior).
        state
            .ConsumeAsync("nonce", Arg.Any<CancellationToken>())
            .Returns(new TwitchOAuthFlowState("user"));
        auth.HandleTwitchCallbackAsync(
                Arg.Any<OAuthCallbackDto>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Auth("acc-tok", "ref-tok")));

        IActionResult result = await controller.HandleTwitchCallback(
            "code",
            "nonce",
            Substitute.For<IInviteCodeService>(),
            Substitute.For<IIdentityJoinService>(),
            default
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<StatusResponseDto<object>>();

        // No refresh cookie is set on the default path.
        controller
            .Response.Headers["Set-Cookie"]
            .ToString()
            .Should()
            .NotContain("nnz_refresh_token");
    }

    [Fact]
    public async Task Logout_ClearsTheRefreshCookie_SoAReloadCannotSilentlyReauth()
    {
        (AuthController controller, IAuthService auth, _) = Build();
        Guid userId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        auth.LogoutAsync(userId, sessionId, Arg.Any<CancellationToken>()).Returns(Result.Success());
        controller.ControllerContext.HttpContext.User = new(
            new ClaimsIdentity(
                [
                    new(ClaimTypes.NameIdentifier, userId.ToString()),
                    new("sid", sessionId.ToString()),
                ],
                "test"
            )
        );

        await controller.Logout(Substitute.For<IPlatformAdminService>(), default);

        // The server-side session is revoked AND the cookie is deleted (emitted with an empty value + past
        // expiry, on the same path it was set with) — otherwise the browser keeps a working refresh token.
        await auth.Received(1).LogoutAsync(userId, sessionId, Arg.Any<CancellationToken>());
        string setCookie = controller.Response.Headers["Set-Cookie"].ToString().ToLowerInvariant();
        setCookie.Should().Contain("nnz_refresh_token=;");
        setCookie.Should().Contain("path=/api/v1/auth");
        setCookie.Should().Contain("expires=");
        // Its Path=/ marker companion is cleared too, or a logged-out visitor would still route into the
        // dashboard shell at "/" on their next visit despite having no working session.
        setCookie.Should().Contain("nnz_session=;");
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    private static AuthResultDto Auth(string access, string refresh) =>
        new(
            access,
            refresh,
            ExpiresAt,
            new(
                Guid.NewGuid().ToString(),
                "stoney",
                "Stoney",
                ProfileImageUrl: null,
                Email: null,
                CreatedAt: DateTime.UtcNow,
                LastLoginAt: DateTime.UtcNow
            )
        );

    private static (
        AuthController Controller,
        IAuthService Auth,
        ITwitchOAuthStateService State
    ) Build()
    {
        IUserService userService = Substitute.For<IUserService>();
        IAuthService authService = Substitute.For<IAuthService>();
        ITwitchOAuthStateService state = Substitute.For<ITwitchOAuthStateService>();
        // No explicit (non-loopback) App:BaseUrl, so the public origin resolves from the request host — the
        // served-web flow must land back on the exact origin the dashboard was served from (the tunnel/domain).
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["App:BaseUrl"] = "http://localhost:5080" }
            )
            .Build();

        DefaultHttpContext http = new();
        // ResolvePublicOrigin() falls to the request host when App:BaseUrl is loopback (the auto-set default).
        http.Request.Scheme = "https";
        http.Request.Host = new("dash.example.test");

        AuthController controller = new(
            userService,
            authService,
            config,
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
            ControllerContext = new() { HttpContext = http },
        };
        return (controller, authService, state);
    }
}
