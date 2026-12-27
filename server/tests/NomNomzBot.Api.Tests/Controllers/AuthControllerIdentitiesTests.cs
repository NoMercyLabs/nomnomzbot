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
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// <c>GET auth/identities</c> (platform-identity §5) is self-scoped: it lists the identities of the JWT
/// <c>sub</c> only, and rejects a request with no usable <c>sub</c> claim.
/// </summary>
public sealed class AuthControllerIdentitiesTests
{
    private static AuthController Build(IUserIdentityService identities, ClaimsPrincipal user) =>
        new(
            Substitute.For<IUserService>(),
            Substitute.For<IAuthService>(),
            new ConfigurationBuilder().Build(),
            TestHostEnvironment.Development,
            TimeProvider.System,
            Substitute.For<ITwitchOAuthStateService>(),
            Substitute.For<ILoginProviderRegistry>(),
            identities,
            [],
            [],
            Substitute.For<IExternalLoginService>(),
            Substitute.For<ISessionService>(),
            Substitute.For<ISystemCredentialsProvider>(),
            Substitute.For<IImpersonationSessionService>(),
            Substitute.For<Application.Abstractions.Auth.IViewAsScope>()
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = user } },
        };

    [Fact]
    public async Task GetMyIdentities_returns_the_callers_identities()
    {
        Guid userId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
        UserIdentityDto identity = new(
            Guid.Parse("0192a000-0000-7000-8000-0000000000c1"),
            "twitch",
            "12345",
            "streamer",
            "Streamer",
            null,
            true,
            DateTime.UtcNow,
            null
        );
        IUserIdentityService svc = Substitute.For<IUserIdentityService>();
        svc.ListAsync(userId, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<UserIdentityDto>>([identity]));

        ClaimsPrincipal user = new(
            new ClaimsIdentity([new(ClaimTypes.NameIdentifier, userId.ToString())], "test")
        );

        IActionResult result = await Build(svc, user).GetMyIdentities(default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<UserIdentityDto>> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<IReadOnlyList<UserIdentityDto>>>()
            .Subject;
        body.Data.Should().ContainSingle().Which.Provider.Should().Be("twitch");
    }

    [Fact]
    public async Task GetMyIdentities_without_a_valid_sub_is_unauthorized()
    {
        AuthController controller = Build(
            Substitute.For<IUserIdentityService>(),
            new(new ClaimsIdentity())
        );

        IActionResult result = await controller.GetMyIdentities(default);

        result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task UnlinkIdentity_passes_the_callers_sub_and_returns_ok_on_success()
    {
        Guid userId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
        Guid identityId = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
        IUserIdentityService svc = Substitute.For<IUserIdentityService>();
        svc.UnlinkAsync(userId, identityId, Arg.Any<CancellationToken>()).Returns(Result.Success());

        IActionResult result = await Build(svc, Principal(userId))
            .UnlinkIdentity(identityId, default);

        result.Should().BeOfType<OkObjectResult>();
        await svc.Received(1).UnlinkAsync(userId, identityId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnlinkIdentity_maps_the_primary_refusal_to_conflict()
    {
        Guid userId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
        Guid identityId = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
        IUserIdentityService svc = Substitute.For<IUserIdentityService>();
        svc.UnlinkAsync(userId, identityId, Arg.Any<CancellationToken>())
            .Returns(Result.Failure("Can't unlink your primary identity.", "PRIMARY_IDENTITY"));

        IActionResult result = await Build(svc, Principal(userId))
            .UnlinkIdentity(identityId, default);

        result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task SetPrimaryIdentity_returns_the_new_primary_on_success()
    {
        Guid userId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
        Guid identityId = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
        UserIdentityDto dto = new(
            identityId,
            "kick",
            "k-1",
            "kicker",
            "Kicker",
            null,
            true,
            DateTime.UtcNow,
            null
        );
        IUserIdentityService svc = Substitute.For<IUserIdentityService>();
        svc.SetPrimaryAsync(userId, identityId, Arg.Any<CancellationToken>())
            .Returns(Result.Success(dto));

        IActionResult result = await Build(svc, Principal(userId))
            .SetPrimaryIdentity(identityId, default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<UserIdentityDto> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<UserIdentityDto>>()
            .Subject;
        body.Data!.IsPrimary.Should().BeTrue();
        body.Data.Provider.Should().Be("kick");
    }

    [Fact]
    public async Task SetPrimaryIdentity_maps_not_found_to_404()
    {
        Guid userId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
        Guid identityId = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
        IUserIdentityService svc = Substitute.For<IUserIdentityService>();
        svc.SetPrimaryAsync(userId, identityId, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<UserIdentityDto>("Identity not found.", "IDENTITY_NOT_FOUND"));

        IActionResult result = await Build(svc, Principal(userId))
            .SetPrimaryIdentity(identityId, default);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    private static ClaimsPrincipal Principal(Guid userId) =>
        new(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, userId.ToString())], "test"));
}
