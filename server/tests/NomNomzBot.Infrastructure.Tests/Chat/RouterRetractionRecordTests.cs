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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the bot records its own delete or ban in the retracted-chat registry BEFORE the platform call returns,
/// so the overlay push of that same line (which runs after the moderation handler) already sees it as removed.
/// </summary>
public sealed class RouterRetractionRecordTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-0000000000e9");

    private static async Task<(
        ChatPlatformRouter Router,
        IChatPlatform Twitch,
        RetractedChatRegistry Registry
    )> BuildAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new Channel
            {
                Id = Tenant,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "tw1",
                TwitchChannelId = "tw1",
                Name = "tw1",
                NameNormalized = "tw1",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        await db.SaveChangesAsync();

        IChatPlatform twitch = Substitute.For<IChatPlatform>();
        twitch.Provider.Returns(AuthEnums.Platform.Twitch);
        RetractedChatRegistry registry = new(TimeProvider.System);

        ChatPlatformRouter router = new(
            [twitch],
            db,
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [],
            NullLogger<ChatPlatformRouter>.Instance,
            registry
        );
        return (router, twitch, registry);
    }

    [Fact]
    public async Task A_bot_delete_records_the_message_id_before_the_platform_call_returns()
    {
        (ChatPlatformRouter router, IChatPlatform twitch, RetractedChatRegistry registry) =
            await BuildAsync();
        DateTimeOffset seenAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        bool recordedDuringCall = false;
        twitch
            .DeleteMessageAsync(Tenant, "spam-1", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                recordedDuringCall = registry.IsRetracted(Tenant, "spam-1", "twitch", "u", seenAt);
                return Task.FromResult(true);
            });

        bool deleted = await router.DeleteMessageAsync(Tenant, "spam-1");

        deleted.Should().BeTrue();
        recordedDuringCall.Should().BeTrue();
        registry.IsRetracted(Tenant, "other-msg", "twitch", "u", seenAt).Should().BeFalse();
    }

    [Fact]
    public async Task A_bot_ban_records_the_chatter_before_the_platform_call_returns()
    {
        (ChatPlatformRouter router, IChatPlatform twitch, RetractedChatRegistry registry) =
            await BuildAsync();
        DateTimeOffset seenAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        bool recordedDuringCall = false;
        twitch
            .BanUserAsync(Tenant, "spammer-1", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                recordedDuringCall = registry.IsRetracted(
                    Tenant,
                    "m",
                    "twitch",
                    "spammer-1",
                    seenAt
                );
                return Task.FromResult(true);
            });

        bool banned = await router.BanUserAsync(Tenant, "spammer-1", reason: "spam");

        banned.Should().BeTrue();
        recordedDuringCall.Should().BeTrue();
        registry.IsRetracted(Tenant, "m", "twitch", "bystander", seenAt).Should().BeFalse();
    }
}
