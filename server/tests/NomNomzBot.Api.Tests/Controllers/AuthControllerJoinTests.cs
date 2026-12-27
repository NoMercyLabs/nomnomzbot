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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Caching;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A sign-in with link=true, with the real single-use state. Joining can remove a person, so it runs once and
/// only in the browser session that asked for it.
/// </summary>
public sealed class AuthControllerJoinTests
{
    private const string Site = "https://dev.nomnomz.bot";
    private const string ExpiredPage = $"{Site}/login?error=expired&provider=twitch";

    private static readonly Guid Person = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");

    private static readonly ExternalIdentityProof Proof = new(
        AuthEnums.Platform.Twitch,
        "1001",
        "older",
        DisplayName: "Older",
        AvatarUrl: null,
        ConnectionId: null
    );

    private readonly IAuthService _auth = Substitute.For<IAuthService>();
    private readonly ISessionService _sessions = Substitute.For<ISessionService>();
    private readonly IIdentityJoinService _joins = Substitute.For<IIdentityJoinService>();
    private readonly TwitchOAuthStateService _state = new(
        new MemoryCacheService(
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<MemoryCacheService>.Instance
        )
    );
    private string _issued = string.Empty;

    public AuthControllerJoinTests()
    {
        _auth
            .GetTwitchOAuthUrl(
                TwitchLoginRole.Person,
                Arg.Do<string>(state => _issued = state),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<Guid?>()
            )
            .Returns(Result.Success("https://id.twitch.tv/oauth2/authorize?x=1"));
        _auth
            .ProveTwitchIdentityAsync(Arg.Any<OAuthCallbackDto>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Proof));
        _sessions
            .PeekSessionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<AuthSessionDto>("Invalid refresh token.", "INVALID_TOKEN"));
        RememberSession("first-browser");
        RememberSession("second-browser");
        _joins
            .JoinAsync(Person, Proof, Arg.Any<AuthContextDto>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new IdentityJoin(MovedSignIn(), OlderSession())));
    }

    [Fact]
    public async Task The_browser_gets_the_session_of_the_older_person_and_a_used_state_does_nothing()
    {
        await StartAsync("first-browser");

        AuthController first = Controller("first-browser");
        IActionResult joined = await CallbackAsync(first);
        IActionResult again = await CallbackAsync(Controller("first-browser"));

        UrlOf(joined).Should().StartWith($"{Site}/app#access_token=older-access");
        first
            .Response.Headers.SetCookie.ToString()
            .Should()
            .Contain("nnz_refresh_token=older-refresh");
        UrlOf(again).Should().Be(ExpiredPage);
        _joins.ReceivedCalls().Should().ContainSingle();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("signed-out")]
    [InlineData("second-browser")]
    public async Task A_join_that_comes_back_without_its_own_session_joins_nobody(string? cookie)
    {
        await StartAsync("first-browser");

        IActionResult result = await CallbackAsync(Controller(cookie));

        UrlOf(result).Should().Be(ExpiredPage);
        _joins.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_join_without_a_session_never_leaves_for_twitch()
    {
        IActionResult result = await StartAsync(cookie: null);

        UrlOf(result).Should().Be(ExpiredPage);
        _issued.Should().BeEmpty();
    }

    private void RememberSession(string cookie)
    {
        AuthSessionDto session = new(
            Guid.CreateVersion7(),
            Person,
            BroadcasterId: null,
            AuthEnums.ClientType.Web,
            DateTime.UtcNow,
            DateTime.UtcNow.AddDays(30),
            IsRevoked: false
        );
        _sessions
            .PeekSessionAsync(cookie, Arg.Any<CancellationToken>())
            .Returns(Result.Success(session));
    }

    private Task<IActionResult> StartAsync(string? cookie) =>
        Controller(cookie)
            .StartTwitchOAuth(
                redirect_uri: null,
                client: "web",
                return_to: "/app",
                return_route: null,
                role: null,
                link: true
            );

    private Task<IActionResult> CallbackAsync(AuthController controller) =>
        controller.HandleTwitchCallback(
            "code",
            _issued,
            Substitute.For<IInviteCodeService>(),
            _joins,
            default
        );

    private static string UrlOf(IActionResult result) =>
        result.Should().BeOfType<RedirectResult>().Subject.Url;

    private static UserIdentityDto MovedSignIn() =>
        new(
            Guid.CreateVersion7(),
            AuthEnums.Platform.Kick,
            "2002",
            "newcomer",
            "Newcomer",
            ProviderAvatarUrl: null,
            IsPrimary: false,
            LinkedAt: DateTime.UtcNow,
            LastLoginAt: null
        );

    private static AuthResultDto OlderSession() =>
        new(
            "older-access",
            "older-refresh",
            DateTime.UtcNow.AddHours(1),
            new(
                Guid.CreateVersion7().ToString(),
                "older",
                "Older",
                ProfileImageUrl: null,
                Email: null,
                CreatedAt: DateTime.UtcNow,
                LastLoginAt: DateTime.UtcNow
            )
        );

    private AuthController Controller(string? cookie)
    {
        DefaultHttpContext http = new();
        http.Request.Scheme = "https";
        http.Request.Host = new("dev.nomnomz.bot");
        if (cookie is not null)
            http.Request.Headers.Cookie = $"nnz_refresh_token={cookie}";
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["App:BaseUrl"] = Site })
            .Build();

        return new(
            Substitute.For<IUserService>(),
            _auth,
            config,
            TestHostEnvironment.Production,
            TimeProvider.System,
            _state,
            Substitute.For<ILoginProviderRegistry>(),
            Substitute.For<IUserIdentityService>(),
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            _sessions,
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<IViewAsScope>()
        )
        {
            ControllerContext = new() { HttpContext = http },
        };
    }
}
