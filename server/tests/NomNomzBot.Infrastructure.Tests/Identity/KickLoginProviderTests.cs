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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity.Login;
using NomNomzBot.Infrastructure.Integrations;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Behavioural proof for <see cref="KickLoginProvider"/> (platform-identity §10.3): the authorize URL carries the
/// resolved client id, the caller's state, and the PKCE S256 challenge; a code exchange parses Kick's token +
/// <c>/public/v1/users</c> envelope, and proves the identity as an <see cref="ExternalIdentityProof"/>.
/// </summary>
public sealed class KickLoginProviderTests
{
    private const string RedirectUri = "https://api.nomnomz.bot/api/v1/auth/kick/callback";

    private const string TokenJson =
        """{"access_token":"kick-access","refresh_token":"kick-refresh","expires_in":3600,"token_type":"Bearer","scope":"user:read"}""";

    private const string UsersJson =
        """{"data":[{"user_id":778,"name":"kickstreamer","email":"streamer@kick.com","profile_picture":"https://cdn.kick/p.png"}],"message":"OK"}""";

    [Fact]
    public async Task BuildAuthorizeUrlAsync_carries_the_client_id_state_and_pkce_challenge()
    {
        StubHandler handler = new();
        KickLoginProvider provider = Build(handler);

        Result<Uri> result = await provider.BuildAuthorizeUrlAsync(
            state: "state-xyz",
            redirectUri: RedirectUri,
            codeChallenge: "challenge-abc"
        );

        result.IsSuccess.Should().BeTrue();
        result
            .Value.GetLeftPart(UriPartial.Path)
            .Should()
            .Be("https://id.kick.com/oauth/authorize");
        string query = WebUtility.UrlDecode(result.Value.Query);
        query.Should().Contain("client_id=kick-client-id");
        query.Should().Contain("state=state-xyz");
        query.Should().Contain("code_challenge=challenge-abc");
        query.Should().Contain("code_challenge_method=S256");
    }

    [Fact]
    public async Task ExchangeCodeAsync_when_approved_proves_the_identity_and_stores_no_token()
    {
        StubHandler handler = new();
        handler.When(TokenEndpoint, HttpStatusCode.OK, TokenJson);
        handler.When(UserInfoEndpoint, HttpStatusCode.OK, UsersJson);
        KickLoginProvider provider = Build(handler);

        Result<ExternalIdentityProof> result = await provider.ExchangeCodeAsync(
            code: "auth-code-1",
            redirectUri: RedirectUri,
            codeVerifier: "verifier-1"
        );

        result.IsSuccess.Should().BeTrue();
        ExternalIdentityProof proof = result.Value;
        proof.Provider.Should().Be(AuthEnums.LoginProvider.Kick);
        proof.ProviderUserId.Should().Be("778");
        proof.Username.Should().Be("kickstreamer");
        proof.DisplayName.Should().Be("kickstreamer");
        proof.AvatarUrl.Should().Be("https://cdn.kick/p.png");
        proof.ConnectionId.Should().BeNull();

        // The identity call carried the freshly issued bearer token.
        handler.LastAuthorization(UserInfoEndpoint).Should().Be("Bearer kick-access");
    }

    // ── harness ──────────────────────────────────────────────────────────────

    private const string TokenEndpoint = "https://id.kick.com/oauth/token";
    private const string UserInfoEndpoint = "https://api.kick.com/public/v1/users";

    private static KickLoginProvider Build(StubHandler handler)
    {
        ISystemCredentialsProvider credentials = Substitute.For<ISystemCredentialsProvider>();
        credentials
            .GetClientIdAsync(AuthEnums.LoginProvider.Kick, Arg.Any<CancellationToken>())
            .Returns("kick-client-id");
        credentials
            .GetAsync(AuthEnums.LoginProvider.Kick, Arg.Any<CancellationToken>())
            .Returns(new SystemAppCredentials("kick-client-id", "kick-client-secret"));

        return new(
            new SingleClientFactory(handler),
            credentials,
            new OAuthProviderRegistry(new ConfigurationBuilder().Build()),
            TimeProvider.System
        );
    }

    /// <summary>Routes each request to the canned response registered for its endpoint, recording what was sent.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _responses =
            new();
        private readonly Dictionary<string, string?> _lastAuthorization = new();

        public void When(string endpoint, HttpStatusCode status, string body) =>
            _responses[endpoint] = (status, body);

        public string? LastAuthorization(string endpoint) =>
            _lastAuthorization.TryGetValue(endpoint, out string? auth) ? auth : null;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string endpoint = request.RequestUri!.GetLeftPart(UriPartial.Path);
            if (request.Headers.TryGetValues("Authorization", out IEnumerable<string>? values))
                _lastAuthorization[endpoint] = string.Join(' ', values);

            (HttpStatusCode status, string body) = _responses[endpoint];
            return new(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
