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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// WP-MOD-10: a pipeline ban, timeout or warn on a channel that never signed up is signed by the acting
/// moderator the resolver picks, never by the stub owner who has no token. The signed-up case, signed by the
/// owner, is proven through the real resolver in <see cref="PipelineModerationLogTests"/>.
/// </summary>
public sealed class PipelineModerationSignerTests
{
    private const string ViewerId = "5005";
    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c01");
    private static readonly Guid StubOwner = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000c02");
    private static readonly Guid Moderator = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000c03");

    private readonly ModerationServiceTestDbContext _db = ModerationServiceTestDbContext.New();
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly IActingModeratorResolverService _resolver =
        Substitute.For<IActingModeratorResolverService>();

    private async Task<PipelineModerationService> NotSignedUpChannelAsync()
    {
        _db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = "1001",
                OwnerUserId = StubOwner,
                IsOnboarded = false,
                Name = "c",
                NameNormalized = "c",
                Provider = AuthEnums.Platform.Twitch,
            }
        );
        await _db.SaveChangesAsync();
        _resolver
            .ResolveAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ActingModerator(Moderator, "1001")));
        return new(_db, _moderation, Substitute.For<IChatProvider>(), _resolver);
    }

    private static Result<ModerationActionResult> Applied() =>
        Result.Success(new ModerationActionResult(true, null));

    [Fact]
    public async Task Ban_IsSignedByTheActingModerator()
    {
        PipelineModerationService service = await NotSignedUpChannelAsync();
        _moderation
            .BanAsync(
                Tenant.ToString(),
                Moderator,
                ViewerId,
                "spam",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());

        Result<ModerationActionResult> result = await service.BanAsync(Tenant, ViewerId, "spam");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await _moderation
            .DidNotReceive()
            .BanAsync(
                Arg.Any<string>(),
                StubOwner,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Timeout_IsSignedByTheActingModerator()
    {
        PipelineModerationService service = await NotSignedUpChannelAsync();
        _moderation
            .TimeoutAsync(
                Tenant.ToString(),
                Moderator,
                ViewerId,
                600,
                "caps",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());

        Result<ModerationActionResult> result = await service.TimeoutAsync(
            Tenant,
            ViewerId,
            600,
            "caps"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task Warn_IsSignedByTheActingModerator()
    {
        PipelineModerationService service = await NotSignedUpChannelAsync();
        _moderation
            .WarnUserAsync(
                Tenant.ToString(),
                Moderator,
                ViewerId,
                "be kind",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Applied());

        Result<ModerationActionResult> result = await service.WarnAsync(
            Tenant,
            ViewerId,
            "be kind"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task WithNoActingModerator_NothingIsSent()
    {
        PipelineModerationService service = await NotSignedUpChannelAsync();
        _resolver
            .ResolveAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ActingModerator>("nobody reading", "NO_ACTING_IDENTITY"));

        Result<ModerationActionResult> result = await service.BanAsync(Tenant, ViewerId, "spam");

        result.ErrorCode.Should().Be("NO_ACTING_IDENTITY");
        _moderation.ReceivedCalls().Should().BeEmpty("no moderation call is made in nobody's name");
    }
}
