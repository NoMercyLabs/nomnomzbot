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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The people pages with two people who share the number 4242, one on Twitch and one on Kick: each page shows
/// and changes only its own person.
/// </summary>
public sealed class SharedPlatformIdPeoplePageTests : IDisposable
{
    private const string SharedId = "4242";
    private const string Kick = AuthEnums.Platform.Kick;
    private const string Twitch = AuthEnums.Platform.Twitch;

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e01");
    private static readonly Guid TwitchPerson = Guid.Parse("0192a000-0000-7000-8000-000000000e02");
    private static readonly Guid KickPerson = Guid.Parse("0192a000-0000-7000-8000-000000000e03");

    private readonly CommunityControllerTestDbContext _db = CommunityControllerTestDbContext.New();
    private readonly ITwitchModeratorsApi _moderators = Substitute.For<ITwitchModeratorsApi>();

    public SharedPlatformIdPeoplePageTests()
    {
        AddPerson(TwitchPerson, "twitch_person", SharedId);
        AddPerson(KickPerson, "kick_person", twitchId: null);
        _db.UserIdentities.Add(
            new()
            {
                UserId = KickPerson,
                Provider = Kick,
                ProviderUserId = SharedId,
                ProviderUsername = "kick_person",
                IsPrimary = true,
            }
        );
        AddLine(Twitch, "hello from twitch");
        AddLine(Kick, "hello from kick");
        AddLine(Kick, "kick again");
        AddProfile(TwitchPerson, watchSeconds: 3600);
        AddProfile(KickPerson, watchSeconds: 7200);
        _db.SaveChanges();

        _moderators
            .GetVipsByUserIdAsync(
                Channel,
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new(SharedId, "twitch_person", "twitch_person")],
                        null,
                        1
                    )
                )
            );
        _moderators
            .GetModeratorsByUserIdAsync(
                Channel,
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
    }

    public void Dispose() => _db.Dispose();

    private void AddPerson(Guid id, string name, string? twitchId) =>
        _db.Users.Add(
            new()
            {
                Id = id,
                TwitchUserId = twitchId,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
            }
        );

    private void AddLine(string platform, string text) =>
        _db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                CreatedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc),
                BroadcasterId = Channel,
                Provider = platform,
                UserId = SharedId,
                Username = platform,
                DisplayName = platform,
                UserType = "viewer",
                Message = text,
            }
        );

    private void AddProfile(Guid person, long watchSeconds) =>
        _db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Channel,
                ViewerUserId = person,
                ViewerTwitchUserId = SharedId,
                TotalWatchSeconds = watchSeconds,
                TotalMessages = 80,
                FirstSeenAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LastSeenAt = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            }
        );

    private CommunityController Community(IModerationService? moderation = null)
    {
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(TwitchPerson.ToString());
        return CommunityControllerTests.Build(
            _db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: _moderators,
            currentUser: currentUser,
            moderationService: moderation
        );
    }

    private async Task<Dictionary<string, CommunityController.CommunityUserDto>> ListAsync(
        string? role
    )
    {
        IActionResult result = await Community()
            .ListMembers(Channel.ToString(), new() { Take = 25 }, role, null, default);
        PaginatedResponse<CommunityController.CommunityUserDto> page =
            (PaginatedResponse<CommunityController.CommunityUserDto>)
                ((OkObjectResult)result).Value!;
        return page.Data.ToDictionary(row => row.Platform);
    }

    private static T Body<T>(IActionResult result) =>
        ((StatusResponseDto<T>)((OkObjectResult)result).Value!).Data!;

    private async Task<CommunityController.UserDetailDto> DetailAsync(string platform) =>
        Body<CommunityController.UserDetailDto>(
            await Community().GetUserDetail(Channel.ToString(), SharedId, default, platform)
        );

    [Theory]
    [InlineData(null)]
    [InlineData("regular")]
    public async Task The_people_list_holds_both_people_with_their_own_facts(string? role)
    {
        Dictionary<string, CommunityController.CommunityUserDto> rows = await ListAsync(role);

        rows.Should().HaveCount(2);
        rows[Twitch].Id.Should().Be(SharedId);
        rows[Twitch].InternalUserId.Should().Be(TwitchPerson);
        rows[Twitch].MessageCount.Should().Be(1);
        rows[Twitch].WatchHours.Should().Be(1);
        rows[Kick].Id.Should().Be(SharedId);
        rows[Kick].InternalUserId.Should().Be(KickPerson);
        rows[Kick].DisplayName.Should().Be("kick_person");
        rows[Kick].MessageCount.Should().Be(2);
        rows[Kick].WatchHours.Should().Be(2);
    }

    [Fact]
    public async Task A_kick_moderator_is_listed_and_does_not_make_the_twitch_person_one()
    {
        _db.ChannelModerators.Add(new() { ChannelId = Channel, UserId = KickPerson });
        await _db.SaveChangesAsync();

        Dictionary<string, CommunityController.CommunityUserDto> moderators = await ListAsync(
            "moderator"
        );
        Dictionary<string, CommunityController.CommunityUserDto> everybody = await ListAsync(null);

        moderators.Should().ContainSingle().Which.Value.InternalUserId.Should().Be(KickPerson);
        everybody[Kick].TrustLevel.Should().Be("moderator");
        everybody[Twitch].TrustLevel.Should().Be("viewer");
    }

    [Fact]
    public async Task The_person_page_shows_the_person_of_the_platform_and_asks_twitch_only_for_a_twitch_person()
    {
        CommunityController.UserDetailDto kick = await DetailAsync(Kick);

        kick.InternalUserId.Should().Be(KickPerson);
        kick.Platform.Should().Be(Kick);
        kick.MessageCount.Should().Be(2);
        kick.WatchHours.Should().Be(2);
        kick.RecentActivity.Select(line => line.Content)
            .Should()
            .BeEquivalentTo("hello from kick", "kick again");
        kick.IsVip.Should().BeNull("Twitch knows another person by this number");
        _moderators.ReceivedCalls().Should().BeEmpty();

        CommunityController.UserDetailDto twitch = await DetailAsync(Twitch);

        twitch.InternalUserId.Should().Be(TwitchPerson);
        twitch.MessageCount.Should().Be(1);
        twitch.IsVip.Should().BeTrue();
    }

    [Fact]
    public async Task A_call_without_a_platform_or_with_our_own_id_finds_the_right_person()
    {
        CommunityController.UserDetailDto noPlatform = Body<CommunityController.UserDetailDto>(
            await Community().GetUserDetail(Channel.ToString(), SharedId, default)
        );
        CommunityController.UserDetailDto ownId = Body<CommunityController.UserDetailDto>(
            await Community().GetUserDetail(Channel.ToString(), KickPerson.ToString(), default)
        );

        noPlatform.InternalUserId.Should().Be(TwitchPerson);
        ownId.InternalUserId.Should().Be(KickPerson);
        ownId.Platform.Should().Be(Kick);
        ownId.Id.Should().Be(SharedId);
    }

    [Fact]
    public async Task A_trust_level_is_kept_per_person_and_a_twitch_person_keeps_the_old_key()
    {
        await Community()
            .SetTrustLevel(Channel.ToString(), SharedId, new("trusted"), default, Kick);
        await Community().SetTrustLevel(Channel.ToString(), SharedId, new("vip"), default);

        (await _db.Configurations.ToDictionaryAsync(row => row.Key, row => row.Value))
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["trust:kick:4242"] = "trusted",
                    ["trust:4242"] = "vip",
                }
            );
        (await DetailAsync(Kick)).TrustLevel.Should().Be("trusted");
        (await DetailAsync(Twitch)).TrustLevel.Should().Be("vip");
        Dictionary<string, CommunityController.CommunityUserDto> rows = await ListAsync(null);
        rows[Kick].TrustLevel.Should().Be("trusted");
        rows[Twitch].TrustLevel.Should().Be("vip");
    }

    [Fact]
    public async Task A_ban_on_a_kick_channel_marks_the_kick_person_only_and_an_unban_clears_it()
    {
        _db.Channels.Add(
            new()
            {
                Id = Channel,
                Provider = Kick,
                Name = "kick_channel",
                NameNormalized = "kick_channel",
            }
        );
        await _db.SaveChangesAsync();
        IModerationService moderation = Substitute.For<IModerationService>();
        Result<ModerationActionResult> done = Result.Success(
            new ModerationActionResult(true, null)
        );
        moderation.BanAsync(default!, default, default!).ReturnsForAnyArgs(done);
        moderation.UnbanAsync(default!, default, default!).ReturnsForAnyArgs(done);

        await Community(moderation).BanUser(Channel.ToString(), SharedId, new("spam"), default);

        CommunityController.UserDetailDto banned = await DetailAsync(Kick);
        banned.IsBanned.Should().BeTrue();
        banned.BanHistory.Should().ContainSingle().Which.Id.Should().Be("ban:kick:4242");
        (await DetailAsync(Twitch)).IsBanned.Should().BeFalse();
        Dictionary<string, CommunityController.CommunityUserDto> rows = await ListAsync(null);
        rows[Kick].IsBanned.Should().BeTrue();
        rows[Twitch].IsBanned.Should().BeFalse();

        await Community(moderation).UnbanUser(Channel.ToString(), SharedId, default);

        (await _db.Configurations.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task The_public_profile_shows_the_person_of_the_platform()
    {
        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelFollowerAsync(Channel, SharedId, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<TwitchChannelFollower?>(
                    new(SharedId, "twitch_person", "twitch_person", DateTimeOffset.UnixEpoch)
                )
            );
        ViewerProfileController controller = ViewerProfileTests.Build(_db, channels);

        ViewerProfileController.PublicProfileDto kick =
            Body<ViewerProfileController.PublicProfileDto>(
                await controller.GetProfile(Channel.ToString(), SharedId, default, Kick)
            );
        ViewerProfileController.PublicProfileDto twitch =
            Body<ViewerProfileController.PublicProfileDto>(
                await controller.GetProfile(Channel.ToString(), SharedId)
            );

        kick.InternalUserId.Should().Be(KickPerson);
        kick.Platform.Should().Be(Kick);
        kick.PlatformUserId.Should().Be(SharedId);
        kick.TwitchUserId.Should().BeNull();
        kick.FollowedAt.Should().BeNull("the follow on Twitch is of the other person");
        kick.RecentMessages.Select(line => line.Message)
            .Should()
            .BeEquivalentTo("hello from kick", "kick again");
        twitch.InternalUserId.Should().Be(TwitchPerson);
        twitch.FollowedAt.Should().Be(DateTimeOffset.UnixEpoch);
        twitch
            .RecentMessages.Should()
            .ContainSingle()
            .Which.Message.Should()
            .Be("hello from twitch");
    }
}
