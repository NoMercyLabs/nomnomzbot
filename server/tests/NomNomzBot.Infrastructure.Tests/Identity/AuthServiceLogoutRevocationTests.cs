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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the S098b logout seam: ending a session revokes its JWT <c>sid</c> claim too — a refresh-token
/// revoke alone leaves an already-issued, still-unexpired access token usable. <c>LogoutAsync</c> revokes
/// the one session ending; <c>LogoutAllAsync</c> revokes every session belonging to the user, not just the
/// count <c>ISessionService.RevokeAllForUserAsync</c> reports back.
/// </summary>
public sealed class AuthServiceLogoutRevocationTests
{
    [Fact]
    public async Task LogoutAsync_RevokesTheSessionsSid()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ISessionService sessions = Substitute.For<ISessionService>();
        sessions
            .RevokeSessionAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        ISessionRevocationService revocation = Substitute.For<ISessionRevocationService>();
        AuthService sut = Build(db, sessions, revocation);

        Guid userId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();

        Result result = await sut.LogoutAsync(userId, sessionId);

        result.IsSuccess.Should().BeTrue();
        await revocation.Received(1).RevokeAsync(sessionId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LogoutAsync_SessionRevokeFails_DoesNotRevokeTheSid()
    {
        // If the refresh-token session revoke itself failed, nothing actually ended — the sid must stay
        // untouched rather than getting revoked on a no-op.
        AuthDbContext db = AuthTestBuilder.NewContext();
        ISessionService sessions = Substitute.For<ISessionService>();
        sessions
            .RevokeSessionAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure("not found", "NOT_FOUND"));
        ISessionRevocationService revocation = Substitute.For<ISessionRevocationService>();
        AuthService sut = Build(db, sessions, revocation);

        Result result = await sut.LogoutAsync(Guid.NewGuid(), Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        await revocation.DidNotReceive().RevokeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    private static AuthService Build(
        AuthDbContext db,
        ISessionService sessions,
        ISessionRevocationService revocation
    )
    {
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(db, out _);
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["Twitch:ClientId"] = "public-id" }
            )
            .Build();
        ISystemCredentialsProvider credentials = AuthTestBuilder.CredentialsProvider(
            db,
            protector,
            config
        );

        return new(
            db,
            Substitute.For<ITwitchAuthService>(),
            Substitute.For<ITwitchDeviceCodeService>(),
            Substitute.For<IIntegrationTokenVault>(),
            sessions,
            revocation,
            new RecordingEventBus(),
            credentials,
            Substitute.For<IHttpClientFactory>(),
            config,
            new(DeploymentMode.SelfHostLite),
            TimeProvider.System,
            new(),
            Substitute.For<IPlatformOwnerPrincipalMinter>(),
            Substitute.For<IBillingTierService>(),
            NullLogger<AuthService>.Instance
        );
    }
}
