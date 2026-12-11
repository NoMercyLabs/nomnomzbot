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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The streamer and the bot are protected from a ban or timeout on every platform, by the platform's own id:
/// the streamer's other channels and linked accounts count, and the same number on another platform does not.
/// </summary>
public sealed class ProtectedAccountsTests
{
    private static readonly Guid TwitchTenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c01");
    private static readonly Guid YouTubeTenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c02");
    private static readonly Guid Owner = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624c03");

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

    public ProtectedAccountsTests()
    {
        AddChannel(TwitchTenant, Owner, AuthEnums.Platform.Twitch, "1001");
        AddChannel(YouTubeTenant, Owner, AuthEnums.Platform.YouTube, "UCstreamer");
        AddChannel(Guid.NewGuid(), Guid.NewGuid(), AuthEnums.Platform.YouTube, "UCsomeoneelse");
    }

    private void AddChannel(Guid id, Guid owner, string provider, string externalId)
    {
        _db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = owner,
                Provider = provider,
                TwitchChannelId = provider == AuthEnums.Platform.Twitch ? externalId : null,
                ExternalChannelId = externalId,
                Name = externalId,
                NameNormalized = externalId.ToLowerInvariant(),
            }
        );
        _db.SaveChanges();
    }

    private async Task<ProtectedAccount> ClassifyAsync(
        Guid tenant,
        string provider,
        string userId
    ) => await ProtectedAccounts.ClassifyAsync(_db, tenant, provider, userId, default);

    [Fact]
    public async Task The_streamers_youtube_channel_is_protected_on_the_twitch_tenant()
    {
        (await ClassifyAsync(TwitchTenant, AuthEnums.Platform.YouTube, "UCstreamer"))
            .Should()
            .Be(ProtectedAccount.Streamer);
    }

    [Fact]
    public async Task The_streamers_twitch_id_is_protected_on_the_youtube_tenant()
    {
        (await ClassifyAsync(YouTubeTenant, AuthEnums.Platform.Twitch, "1001"))
            .Should()
            .Be(ProtectedAccount.Streamer);
    }

    [Fact]
    public async Task The_same_id_on_another_platform_is_not_the_streamer()
    {
        (await ClassifyAsync(TwitchTenant, AuthEnums.Platform.Kick, "1001"))
            .Should()
            .Be(ProtectedAccount.None);
    }

    [Fact]
    public async Task A_channel_of_another_owner_is_not_protected()
    {
        (await ClassifyAsync(TwitchTenant, AuthEnums.Platform.YouTube, "UCsomeoneelse"))
            .Should()
            .Be(ProtectedAccount.None);
    }

    [Fact]
    public async Task A_linked_kick_account_of_the_streamer_is_protected()
    {
        _db.UserIdentities.Add(
            new()
            {
                UserId = Owner,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "77",
                ProviderUsername = "streamer_kick",
            }
        );
        await _db.SaveChangesAsync();

        (await ClassifyAsync(YouTubeTenant, AuthEnums.Platform.Kick, "77"))
            .Should()
            .Be(ProtectedAccount.Streamer);
    }

    [Fact]
    public async Task An_active_bot_account_is_protected_on_its_own_platform_only()
    {
        _db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.YouTube,
                BotUserId = "UCbot",
                BotUsername = "NomNomzBot",
                IsActive = true,
            }
        );
        _db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Kick,
                BotUserId = "UCstale",
                BotUsername = "OldBot",
                IsActive = false,
            }
        );
        await _db.SaveChangesAsync();

        (await ClassifyAsync(YouTubeTenant, AuthEnums.Platform.YouTube, "UCbot"))
            .Should()
            .Be(ProtectedAccount.Bot);
        (await ClassifyAsync(YouTubeTenant, AuthEnums.Platform.Twitch, "UCbot"))
            .Should()
            .Be(ProtectedAccount.None);
        (await ClassifyAsync(YouTubeTenant, AuthEnums.Platform.Kick, "UCstale"))
            .Should()
            .Be(ProtectedAccount.None);
    }
}
