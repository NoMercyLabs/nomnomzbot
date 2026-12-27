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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The banned list holds the bot's own permanent YouTube bans beside Twitch's list, each row naming its platform,
/// and an unban of a YouTube row goes to YouTube — never to Twitch.
/// </summary>
public sealed class ModerationServiceYouTubeBansTests
{
    private static readonly Guid TwitchTenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8a");
    private static readonly Guid YouTubeTenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8b");
    private static readonly Guid OtherChannel = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624b8c");
    private static readonly Guid Operator = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000999");

    private readonly ModerationServiceTestDbContext _db = ModerationServiceTestDbContext.New();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IChannelPlatformModerator _platforms =
        Substitute.For<IChannelPlatformModerator>();

    public ModerationServiceYouTubeBansTests()
    {
        AddChannel(TwitchTenant, AuthEnums.Platform.Twitch, "1001");
        AddChannel(YouTubeTenant, AuthEnums.Platform.YouTube, "UCstreamer");
        _twitch
            .GetBannedUsersAsync(
                TwitchTenant,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBannedUser>(
                        [
                            new(
                                UserId: "100",
                                UserLogin: "griefer",
                                UserName: "Griefer",
                                ExpiresAt: null,
                                CreatedAt: new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
                                Reason: "spam",
                                ModeratorId: "9000",
                                ModeratorLogin: "modalice",
                                ModeratorName: "ModAlice"
                            ),
                        ],
                        NextCursor: null,
                        Total: 1
                    )
                )
            );
    }

    private void AddChannel(Guid id, string provider, string externalId)
    {
        _db.Channels.Add(
            new()
            {
                Id = id,
                Provider = provider,
                TwitchChannelId = externalId,
                ExternalChannelId = externalId,
                OwnerUserId = Guid.NewGuid(),
                Name = externalId,
                NameNormalized = externalId.ToLowerInvariant(),
            }
        );
        _db.SaveChanges();
    }

    private void AddYouTubeBan(
        string bannedChannelId,
        int? durationSeconds = null,
        Guid? tenant = null,
        Guid? primary = null
    )
    {
        _db.YouTubeLiveChatBans.Add(
            new()
            {
                BroadcasterId = tenant ?? YouTubeTenant,
                PrimaryBroadcasterId = primary ?? TwitchTenant,
                LiveChatId = "chat-1",
                BannedChannelId = bannedChannelId,
                BanId = "ban-" + bannedChannelId,
                BanType = durationSeconds is null ? "permanent" : "temporary",
                DurationSeconds = durationSeconds,
                // The test context has no audit interceptor, so the ban time is set here.
                CreatedAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            }
        );
        _db.SaveChanges();
    }

    private ModerationService NewService() =>
        new(
            _db,
            _twitch,
            Substitute.For<ITwitchModeratorsApi>(),
            Substitute.For<IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<IEventBus>(),
            _platforms,
            Substitute.For<ILowTrustStatusService>()
        );

    [Fact]
    public async Task The_list_holds_twitch_bans_and_the_bots_permanent_youtube_bans_with_their_platform()
    {
        AddYouTubeBan("UCtroll");
        AddYouTubeBan("UCtimedout", durationSeconds: 300);
        AddYouTubeBan("UCelsewhere", tenant: OtherChannel, primary: OtherChannel);
        _db.UserIdentities.Add(
            new()
            {
                UserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = "UCtroll",
                ProviderUsername = "troll",
                ProviderDisplayName = "Troll Tube",
            }
        );
        await _db.SaveChangesAsync();

        Result<List<BannedUserDto>> result = await NewService()
            .GetBannedUsersAsync(TwitchTenant.ToString());

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Select(ban => (ban.UserId, ban.Username, ban.Platform))
            .Should()
            .Equal(("UCtroll", "Troll Tube", "youtube"), ("100", "Griefer", "twitch"));
        result.Value[0].BannedBy.Should().BeEmpty();
        result.Value[0].Reason.Should().BeNull();
    }

    [Fact]
    public async Task A_youtube_channel_lists_its_own_bans_and_never_asks_twitch()
    {
        AddYouTubeBan("UCtroll");

        Result<List<BannedUserDto>> result = await NewService()
            .GetBannedUsersAsync(YouTubeTenant.ToString());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Username.Should().Be("UCtroll");
        await _twitch.DidNotReceiveWithAnyArgs().GetBannedUsersAsync(default, default!);
    }

    [Fact]
    public async Task The_streamers_youtube_channel_cannot_be_banned_or_timed_out()
    {
        Result<ModerationActionResult> banned = await NewService()
            .BanAsync(YouTubeTenant.ToString(), Operator, "UCstreamer");
        Result<ModerationActionResult> timedOut = await NewService()
            .TimeoutAsync(YouTubeTenant.ToString(), Operator, "UCstreamer", 600);

        banned.ErrorCode.Should().Be("CANNOT_MODERATE_BROADCASTER");
        timedOut.ErrorCode.Should().Be("CANNOT_MODERATE_BROADCASTER");
        await _platforms.DidNotReceiveWithAnyArgs().BanAsync(default, default!, default!, default);
        _db.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task The_bots_own_youtube_account_cannot_be_banned()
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
        await _db.SaveChangesAsync();

        Result<ModerationActionResult> banned = await NewService()
            .BanAsync(YouTubeTenant.ToString(), Operator, "UCbot");

        banned.ErrorCode.Should().Be("CANNOT_MODERATE_BOT");
        await _platforms.DidNotReceiveWithAnyArgs().BanAsync(default, default!, default!, default);
        _db.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbanning_a_youtube_row_on_the_twitch_channel_goes_to_youtube()
    {
        AddYouTubeBan("UCtroll");
        _platforms
            .UnbanAsync(
                YouTubeTenant,
                AuthEnums.Platform.YouTube,
                "UCtroll",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        Result<ModerationActionResult> result = await NewService()
            .UnbanAsync(TwitchTenant.ToString(), Operator, "UCtroll");

        result.IsSuccess.Should().BeTrue();
        await _platforms
            .Received(1)
            .UnbanAsync(
                YouTubeTenant,
                AuthEnums.Platform.YouTube,
                "UCtroll",
                Arg.Any<CancellationToken>()
            );
        await _twitch.DidNotReceiveWithAnyArgs().UnbanAsOperatorAsync(default, default!, default!);
        // The unban is in the mod log of the chat it was asked in and of the channel that holds the ban.
        _db.Records.Select(record => record.BroadcasterId)
            .Should()
            .BeEquivalentTo([TwitchTenant, YouTubeTenant]);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick)]
    [InlineData(AuthEnums.Platform.YouTube)]
    public async Task Unbanning_a_person_of_another_platform_never_lifts_the_twitch_ban_with_that_number(
        string platform
    )
    {
        Result<ModerationActionResult> result = await NewService()
            .UnbanAsync(TwitchTenant.ToString(), Operator, "100", platform: platform);

        result.ErrorCode.Should().Be("NOT_FOUND");
        await _twitch.DidNotReceiveWithAnyArgs().UnbanAsOperatorAsync(default, default!, default!);
        _db.Records.Should().BeEmpty();
    }
}
