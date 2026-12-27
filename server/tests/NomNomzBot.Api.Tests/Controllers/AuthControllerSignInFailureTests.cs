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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>A web sign-in that does not work ends on the login page with the reason; other clients keep their answer.</summary>
public sealed class AuthControllerSignInFailureTests
{
    private const string LoginPage = "https://bot.test/login";

    private readonly IAuthService _auth = Substitute.For<IAuthService>();
    private readonly ITwitchOAuthStateService _state = Substitute.For<ITwitchOAuthStateService>();
    private readonly ILoginProviderRegistry _registry = Substitute.For<ILoginProviderRegistry>();
    private readonly IAuthCodeLoginProvider _provider = Substitute.For<IAuthCodeLoginProvider>();
    private readonly IExternalLoginService _login = Substitute.For<IExternalLoginService>();

    [Theory]
    [InlineData("access_denied", "refused")]
    [InlineData("server_error", "failed")]
    public async Task A_twitch_answer_without_a_code_names_the_reason(string error, string code)
    {
        _state
            .ConsumeAsync("web.nonce", Arg.Any<CancellationToken>())
            .Returns(new TwitchOAuthFlowState("person", Client: "web"));

        IActionResult result = await TwitchCallbackAsync(code: null, "web.nonce", error);

        UrlOf(result).Should().Be($"{LoginPage}?error={code}&provider=twitch");
    }

    [Fact]
    public async Task A_web_sign_in_whose_state_is_gone_is_expired_and_another_client_keeps_its_400()
    {
        IActionResult web = await TwitchCallbackAsync("code", "web.gone", error: null);
        IActionResult other = await TwitchCallbackAsync("code", "gone", error: null);

        UrlOf(web).Should().Be($"{LoginPage}?error=expired&provider=twitch");
        other.Should().BeOfType<BadRequestObjectResult>();
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("youtube")]
    public async Task A_refusal_at_kick_or_youtube_goes_back_to_the_login_page(string provider)
    {
        RememberExternalSignIn(provider);

        IActionResult result = await ExternalCallbackAsync(provider, code: null, "access_denied");

        UrlOf(result).Should().Be($"{LoginPage}?error=refused&provider={provider}");
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("youtube")]
    public async Task A_blocked_person_is_told_so(string provider)
    {
        RememberExternalSignIn(provider);
        _provider
            .ExchangeCodeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ExternalIdentityProof(
                        provider,
                        "778",
                        "viewer",
                        DisplayName: "Viewer",
                        AvatarUrl: null,
                        ConnectionId: null
                    )
                )
            );
        _login
            .LoginAsync(
                Arg.Any<ExternalIdentityProof>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<AuthResultDto>("Blocked.", "NETWORK_BLOCKED"));

        IActionResult result = await ExternalCallbackAsync(provider, "code", error: null);

        UrlOf(result).Should().Be($"{LoginPage}?error=blocked&provider={provider}");
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("youtube")]
    public async Task A_platform_that_is_off_is_not_set_up(string provider)
    {
        _registry
            .Get(provider)
            .Returns(
                Result.Success(
                    new LoginProviderDescriptor(
                        provider,
                        provider,
                        LoginFlows.AuthCodePkce,
                        $"use_{provider}_login",
                        []
                    )
                )
            );
        _registry
            .EnabledAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<LoginProviderDescriptor>>([]));

        IActionResult result = await Controller()
            .StartExternalAuthorize(
                provider,
                redirect_uri: null,
                client: "web",
                return_to: null,
                default
            );

        UrlOf(result).Should().Be($"{LoginPage}?error=not_set_up&provider={provider}");
    }

    private void RememberExternalSignIn(string provider)
    {
        _provider.Key.Returns(provider);
        _state
            .ConsumeAsync("web.nonce", Arg.Any<CancellationToken>())
            .Returns(
                new TwitchOAuthFlowState(
                    "login",
                    Client: "web",
                    Provider: provider,
                    CodeVerifier: "verifier"
                )
            );
    }

    private Task<IActionResult> TwitchCallbackAsync(string? code, string state, string? error) =>
        Controller()
            .HandleTwitchCallback(
                code,
                state,
                Substitute.For<IInviteCodeService>(),
                Substitute.For<IIdentityJoinService>(),
                default,
                error
            );

    private Task<IActionResult> ExternalCallbackAsync(string provider, string? code, string? error)
    {
        IIntegrationOAuthService connects = Substitute.For<IIntegrationOAuthService>();
        connects
            .PendingProviderAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);
        return Controller()
            .HandleExternalCallback(
                provider,
                code,
                "web.nonce",
                connects,
                Substitute.For<IIdentityJoinService>(),
                default,
                error
            );
    }

    private static string UrlOf(IActionResult result) =>
        result.Should().BeOfType<RedirectResult>().Subject.Url;

    private AuthController Controller()
    {
        DefaultHttpContext http = new();
        http.Request.Scheme = "https";
        http.Request.Host = new("bot.test");
        return new(
            Substitute.For<IUserService>(),
            _auth,
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?> { ["App:BaseUrl"] = "https://bot.test" }
                )
                .Build(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            _state,
            _registry,
            Substitute.For<IUserIdentityService>(),
            [],
            [_provider],
            _login,
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<Application.Abstractions.Auth.IViewAsScope>()
        )
        {
            ControllerContext = new() { HttpContext = http },
        };
    }
}
