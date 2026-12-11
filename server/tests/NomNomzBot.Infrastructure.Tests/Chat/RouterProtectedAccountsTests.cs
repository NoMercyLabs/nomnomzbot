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

using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// The router refuses a ban or timeout of the streamer or the bot before it reaches any platform, on both the
/// tenant path and the explicit-origin path, and still lets an ordinary viewer through.
/// </summary>
public sealed class RouterProtectedAccountsTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000f1");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-0000000000f2");

    private readonly IChatPlatform _kick = Substitute.For<IChatPlatform>();
    private readonly ChatPlatformRouter _router;

    public RouterProtectedAccountsTests()
    {
        _kick.Provider.Returns(AuthEnums.Platform.Kick);
        _kick.BanUserAsync(default, default!, default, default).ReturnsForAnyArgs(true);
        _kick
            .TimeoutUserAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(true);

        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Kick,
                ExternalChannelId = "kick-streamer",
                Name = "kick-streamer",
                NameNormalized = "kick-streamer",
            }
        );
        db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Kick,
                BotUserId = "kick-bot",
                BotUsername = "NomNomzBot",
                IsActive = true,
            }
        );
        db.SaveChanges();

        _router = new(
            [_kick],
            db,
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [],
            NullLogger<ChatPlatformRouter>.Instance
        );
    }

    [Theory]
    [InlineData("kick-streamer")]
    [InlineData("kick-bot")]
    public async Task A_ban_or_timeout_of_a_protected_account_never_reaches_the_platform(
        string target
    )
    {
        IInboundOriginModerator origin = _router;
        InboundModerationOutcome banned = await origin.BanUserAsync(
            Tenant,
            AuthEnums.Platform.Kick,
            target
        );
        InboundModerationOutcome timedOut = await origin.TimeoutUserAsync(
            Tenant,
            AuthEnums.Platform.Kick,
            target,
            600
        );
        IChatProvider tenantPath = _router;
        bool tenantBan = await tenantPath.BanUserAsync(Tenant, target);
        bool tenantTimeout = await tenantPath.TimeoutUserAsync(Tenant, target, 600);

        Assert.Equal(InboundModerationStatus.Failed, banned.Status);
        Assert.Equal(InboundModerationStatus.Failed, timedOut.Status);
        Assert.False(tenantBan);
        Assert.False(tenantTimeout);
        await _kick.DidNotReceiveWithAnyArgs().BanUserAsync(default, default!, default, default);
        await _kick
            .DidNotReceiveWithAnyArgs()
            .TimeoutUserAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task An_ordinary_viewer_is_still_banned()
    {
        IInboundOriginModerator origin = _router;
        InboundModerationOutcome banned = await origin.BanUserAsync(
            Tenant,
            AuthEnums.Platform.Kick,
            "kick-viewer"
        );

        Assert.Equal(InboundModerationStatus.Done, banned.Status);
        await _kick
            .Received(1)
            .BanUserAsync(Tenant, "kick-viewer", null, Arg.Any<CancellationToken>());
    }
}
