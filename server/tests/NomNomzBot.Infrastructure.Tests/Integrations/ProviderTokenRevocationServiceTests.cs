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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Integrations;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// Proves what is posted to each provider's revoke endpoint: the stored access token plus the app
/// credentials that provider's documentation asks for, and that a refusal comes back as a failure result
/// (the callers log it and still remove the connection locally).
/// </summary>
public sealed class ProviderTokenRevocationServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000f8");
    private static readonly Guid ConnectionId = Guid.Parse("0192a000-0000-7000-8000-0000000000f9");

    [Fact]
    public async Task Twitch_posts_the_access_token_and_client_id_to_the_twitch_revoke_endpoint()
    {
        CapturingHandler handler = new();

        Result result = await NewService(handler)
            .RevokeAtProviderAsync(Tenant, ConnectionId, AuthEnums.IntegrationProvider.Twitch);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        CapturedCall call = handler.Calls.Should().ContainSingle().Subject;
        call.Uri.AbsoluteUri.Should().Be("https://id.twitch.tv/oauth2/revoke");
        call.Body.Should().Be("token=stored-access&client_id=app-id");
    }

    [Fact]
    public async Task The_twitch_bot_connection_revokes_at_twitch_with_the_twitch_app()
    {
        CapturingHandler handler = new();
        IChannelCredentialsResolver credentials = Credentials();

        Result result = await NewService(handler, credentials)
            .RevokeAtProviderAsync(Tenant, ConnectionId, "twitch_bot");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        handler.Calls.Should().ContainSingle().Which.Uri.Host.Should().Be("id.twitch.tv");
        await credentials
            .Received(1)
            .ResolveAsync(
                Tenant,
                AuthEnums.IntegrationProvider.Twitch,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Discord_posts_the_token_with_the_client_id_and_secret_to_the_discord_revoke_endpoint()
    {
        CapturingHandler handler = new();

        Result result = await NewService(handler)
            .RevokeAtProviderAsync(Tenant, ConnectionId, AuthEnums.IntegrationProvider.Discord);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        CapturedCall call = handler.Calls.Should().ContainSingle().Subject;
        call.Uri.AbsoluteUri.Should().Be("https://discord.com/api/oauth2/token/revoke");
        call.Body.Should()
            .Contain("token=stored-access")
            .And.Contain("client_id=app-id")
            .And.Contain("client_secret=app-secret");
    }

    [Fact]
    public async Task A_provider_that_answers_an_error_gives_a_failure_result()
    {
        CapturingHandler handler = new() { Status = HttpStatusCode.BadRequest };

        Result result = await NewService(handler)
            .RevokeAtProviderAsync(Tenant, ConnectionId, AuthEnums.IntegrationProvider.Discord);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PROVIDER_REVOKE_FAILED");
    }

    [Fact]
    public async Task A_provider_without_a_revoke_endpoint_makes_no_call_and_succeeds()
    {
        CapturingHandler handler = new();

        Result result = await NewService(handler)
            .RevokeAtProviderAsync(Tenant, ConnectionId, AuthEnums.IntegrationProvider.Spotify);

        result.IsSuccess.Should().BeTrue();
        handler.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_token_that_cannot_be_read_makes_no_call_and_fails()
    {
        CapturingHandler handler = new();
        IIntegrationTokenVault vault = Substitute.For<IIntegrationTokenVault>();
        vault
            .GetAccessTokenAsync(ConnectionId, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<DecryptedTokenDto>("shredded", "TOKEN_SHREDDED"));

        Result result = await NewService(handler, vault: vault)
            .RevokeAtProviderAsync(Tenant, ConnectionId, AuthEnums.IntegrationProvider.Discord);

        result.IsFailure.Should().BeTrue();
        handler.Calls.Should().BeEmpty();
    }

    private static ProviderTokenRevocationService NewService(
        CapturingHandler handler,
        IChannelCredentialsResolver? credentials = null,
        IIntegrationTokenVault? vault = null
    )
    {
        IIntegrationTokenVault tokenVault = vault ?? Vault();
        return new(
            new OAuthProviderRegistry(new ConfigurationBuilder().Build()),
            tokenVault,
            credentials ?? Credentials(),
            new SingleClientFactory(handler),
            NullLogger<ProviderTokenRevocationService>.Instance
        );
    }

    private static IIntegrationTokenVault Vault()
    {
        IIntegrationTokenVault vault = Substitute.For<IIntegrationTokenVault>();
        vault
            .GetAccessTokenAsync(ConnectionId, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new DecryptedTokenDto("stored-access", "access", null, false)));
        return vault;
    }

    private static IChannelCredentialsResolver Credentials()
    {
        IChannelCredentialsResolver credentials = Substitute.For<IChannelCredentialsResolver>();
        credentials
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new SystemAppCredentials("app-id", "app-secret")));
        return credentials;
    }

    private sealed record CapturedCall(Uri Uri, string Body);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public List<CapturedCall> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string body = request.Content switch
            {
                null => string.Empty,
                HttpContent content => await content.ReadAsStringAsync(cancellationToken),
            };
            Calls.Add(new(request.RequestUri!, body));
            return new(Status);
        }
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
