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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Platform.Caching;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves <see cref="CommunityController.ListMembers"/> fills each member's <c>WatchHours</c>/<c>CommandsUsed</c>
/// from the per-viewer-per-channel <see cref="ViewerProfile"/> aggregate — closing the bug where those two fields
/// were hardcoded to 0 (fake data) despite the real totals living on <c>ViewerProfile</c>. A member with no profile
/// row keeps 0/0, which is truthful (no analytics folded yet), not a lie.
/// </summary>
public sealed class CommunityControllerTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();

    internal static CommunityController Build(
        CommunityControllerTestDbContext db,
        ITwitchChannelsApi channels,
        ITwitchUsersApi? users = null,
        ITwitchModeratorsApi? moderators = null,
        ITwitchSubscriptionsApi? subscriptions = null,
        IUserService? userService = null,
        IChatEmoteCatalogue? emoteCatalogue = null,
        ICurrentUserService? currentUser = null,
        Guid? claimUserId = null,
        IModerationService? moderationService = null,
        IRoleResolver? roles = null,
        IActionAuthorizationService? authorization = null
    )
    {
        if (subscriptions is null)
        {
            // Twitch could not answer (no token / scope): the default for tests that do not care about subs.
            subscriptions = Substitute.For<ITwitchSubscriptionsApi>();
            subscriptions
                .GetBroadcasterSubscriptionsAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<IReadOnlyList<string>?>(),
                    Arg.Any<TwitchPageRequest>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(
                    Result.Failure<TwitchPage<TwitchBroadcasterSubscription>>(
                        "no token",
                        TwitchErrorCodes.NoToken
                    )
                );
        }

        CommunityController controller = new(
            db,
            channels,
            moderators ?? Substitute.For<ITwitchModeratorsApi>(),
            subscriptions,
            TimeProvider.System,
            Substitute.For<ICommunityStandingService>(),
            currentUser ?? Substitute.For<ICurrentUserService>(),
            Substitute.For<IViewerProfileService>(),
            users ?? Substitute.For<ITwitchUsersApi>(),
            userService ?? Substitute.For<IUserService>(),
            emoteCatalogue ?? Substitute.For<IChatEmoteCatalogue>(),
            moderationService ?? Substitute.For<IModerationService>(),
            new StreamBanFilter(db),
            roles ?? Substitute.For<IRoleResolver>(),
            authorization ?? Substitute.For<IActionAuthorizationService>(),
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            )
        )
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new(
                        new ClaimsIdentity(
                            [
                                new(
                                    ClaimTypes.NameIdentifier,
                                    (claimUserId ?? Guid.CreateVersion7()).ToString()
                                ),
                            ],
                            "test"
                        )
                    ),
                },
            },
        };
        return controller;
    }

    [Fact]
    public async Task BanUser_under_act_as_bans_as_the_operator()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        Guid subject = Guid.CreateVersion7();
        Guid operatorId = Guid.CreateVersion7();
        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(subject.ToString());
        currentUser.Impersonation.Returns(
            new ImpersonationContext(operatorId, subject, Guid.CreateVersion7())
        );
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            currentUser: currentUser,
            claimUserId: subject,
            moderationService: moderation
        );

        await controller.BanUser(
            Broadcaster.ToString(),
            "twitch-target",
            new CommunityController.BanRequest("spam"),
            CancellationToken.None
        );

        // The shared service path (which refuses the streamer and the bot) gets the ban, attributed to the operator.
        await moderation
            .Received(1)
            .BanAsync(
                Broadcaster.ToString(),
                subject,
                "twitch-target",
                "spam",
                operatorId.ToString(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task UnbanUser_under_act_as_goes_through_the_service_as_the_operator()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        Guid subject = Guid.CreateVersion7();
        Guid operatorId = Guid.CreateVersion7();
        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .UnbanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(subject.ToString());
        currentUser.Impersonation.Returns(
            new ImpersonationContext(operatorId, subject, Guid.CreateVersion7())
        );
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            currentUser: currentUser,
            claimUserId: subject,
            moderationService: moderation
        );

        IActionResult result = await controller.UnbanUser(
            Broadcaster.ToString(),
            "twitch-target",
            CancellationToken.None
        );

        result.Should().BeOfType<NoContentResult>();
        // The shared service path signs the unban like the ban and writes the mod log.
        await moderation
            .Received(1)
            .UnbanAsync(
                Broadcaster.ToString(),
                subject,
                "twitch-target",
                operatorId.ToString(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetPersonEmotes_returns_the_persons_channel_emotes_flattened_with_origin_owner_and_tier()
    {
        Guid person = Guid.CreateVersion7();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        catalogue
            .GetForPersonAsync(person, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ChatEmote>>([
                    new(
                        EmoteProvider.Twitch,
                        "e-1",
                        "personSub",
                        new Dictionary<string, string> { ["1"] = "https://cdn/e-1" },
                        Animated: false,
                        ZeroWidth: false,
                        SetId: "30",
                        OwnerId: "555",
                        Type: "subscriptions",
                        Tier: 2,
                        Origin: ChatEmoteOrigin.Channel,
                        OwnerChannel: new ChatEmoteOwner("555", "personchan", "PersonChan")
                    ),
                ])
            );
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>(),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetPersonEmotes(
            Broadcaster.ToString(),
            person,
            default
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>> body =
            (StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>)ok.Value!;
        ChatController.ChatEmoteCatalogueDto emote = body.Data!.Should().ContainSingle().Subject;
        emote.Code.Should().Be("personSub");
        emote.Origin.Should().Be("channel");
        emote.OwnerId.Should().Be("555");
        emote.OwnerLogin.Should().Be("personchan");
        emote.Type.Should().Be("subscriptions");
        emote.Tier.Should().Be(2);
    }

    [Fact]
    public async Task GetPersonEmotes_returns_an_empty_list_for_a_person_without_emotes()
    {
        Guid person = Guid.CreateVersion7();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        catalogue
            .GetForPersonAsync(person, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<ChatEmote>>([]));
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>(),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetPersonEmotes(
            Broadcaster.ToString(),
            person,
            default
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>> body =
            (StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>)ok.Value!;
        body.Data.Should().BeEmpty();
    }

    [Fact]
    public async Task ListMembers_fills_watch_hours_and_commands_used_from_the_viewer_profile_aggregate()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        // A followed viewer WITH analytics: fractional hours must survive the DTO.
        db.Users.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "twitch-777",
                Username = "regular_raider",
                UsernameNormalized = "regular_raider",
                DisplayName = "Regular_Raider",
            }
        );
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = db.Users.Local.Single().Id,
                ViewerTwitchUserId = "twitch-777",
                TotalWatchSeconds = 7500,
                TotalCommandsUsed = 5,
                TotalMessages = 42,
            }
        );
        // A followed viewer with NO profile row — must stay 0/0 (truthful: no analytics yet).
        db.Users.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "twitch-888",
                Username = "fresh_follow",
                UsernameNormalized = "fresh_follow",
                DisplayName = "Fresh_Follow",
            }
        );
        await db.SaveChangesAsync();

        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelFollowersAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchChannelFollower>(
                        [
                            new(
                                "twitch-777",
                                "regular_raider",
                                "Regular_Raider",
                                new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)
                            ),
                            new(
                                "twitch-888",
                                "fresh_follow",
                                "Fresh_Follow",
                                new(2026, 7, 1, 0, 0, 0, TimeSpan.Zero)
                            ),
                        ],
                        NextCursor: null,
                        Total: 2
                    )
                )
            );

        CommunityController controller = Build(db, channels);

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "follower",
            cursor: null,
            CancellationToken.None
        );

        List<CommunityController.CommunityUserDto> members = Data(result);

        CommunityController.CommunityUserDto withProfile = members.Single(m =>
            m.Id == "twitch-777"
        );
        // The consequence of the fix: real aggregate values, not the old hardcoded 0.
        withProfile.WatchHours.Should().BeApproximately(7500 / 3600.0, 0.000001);
        withProfile.CommandsUsed.Should().Be(5);

        CommunityController.CommunityUserDto withoutProfile = members.Single(m =>
            m.Id == "twitch-888"
        );
        // No profile row → truthfully 0/0, not fabricated.
        withoutProfile.WatchHours.Should().Be(0);
        withoutProfile.CommandsUsed.Should().Be(0);
    }

    [Fact]
    public async Task ListMembers_exposes_the_internal_user_id_for_the_analytics_viewer_endpoint()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        // A follower WITH a local User row — its User.Id is the guid the analytics viewer endpoint keys on.
        Guid knownUserId = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = knownUserId,
                TwitchUserId = "twitch-777",
                Username = "regular_raider",
                UsernameNormalized = "regular_raider",
                DisplayName = "Regular_Raider",
                Color = "#1E90FF",
            }
        );
        await db.SaveChangesAsync();

        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelFollowersAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchChannelFollower>(
                        [
                            new(
                                "twitch-777",
                                "regular_raider",
                                "Regular_Raider",
                                new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)
                            ),
                            // A follower with NO local User row — no internal identity to key on yet.
                            new(
                                "twitch-999",
                                "ghost_follow",
                                "Ghost_Follow",
                                new(2026, 7, 1, 0, 0, 0, TimeSpan.Zero)
                            ),
                        ],
                        NextCursor: null,
                        Total: 2
                    )
                )
            );

        CommunityController controller = Build(db, channels);

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "follower",
            cursor: null,
            CancellationToken.None
        );

        List<CommunityController.CommunityUserDto> members = Data(result);

        // The consequence of the fix: the row now carries the internal User.Id (Id itself stays the Twitch id),
        // so the client can call .../analytics/viewers/{viewerUserId:guid} for a foreign viewer's stats.
        CommunityController.CommunityUserDto withRow = members.Single(m => m.Id == "twitch-777");
        withRow.InternalUserId.Should().Be(knownUserId);
        withRow.Id.Should().Be("twitch-777");
        withRow.Color.Should().Be("#1E90FF");

        // No local User row → null, truthfully (no internal identity folded yet), not a fabricated guid.
        CommunityController.CommunityUserDto noRow = members.Single(m => m.Id == "twitch-999");
        noRow.InternalUserId.Should().BeNull();
        noRow.Color.Should().BeNull();
    }

    [Fact]
    public async Task ListMembers_follower_never_seen_has_no_seen_dates_not_the_follow_date()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelFollowersAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchChannelFollower>(
                        [
                            new(
                                "twitch-999",
                                "quiet_follow",
                                "Quiet_Follow",
                                new(2026, 7, 1, 0, 0, 0, TimeSpan.Zero)
                            ),
                        ],
                        NextCursor: null,
                        Total: 1
                    )
                )
            );

        CommunityController controller = Build(db, channels);

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "follower",
            cursor: null,
            CancellationToken.None
        );

        CommunityController.CommunityUserDto follower = Data(result).Single();

        // A follow is not a sighting: the bot never saw this person, so both dates stay empty.
        follower.FirstSeen.Should().BeNull();
        follower.LastSeen.Should().BeNull();
    }

    [Fact]
    public async Task ListMembers_vip_shows_a_banned_vip_as_banned()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        db.Configurations.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Key = "ban:vip-1",
                Value = BanEntryJson("vip-1", "Vip_One"),
            }
        );
        await db.SaveChangesAsync();
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsAsync(
                Arg.Any<Guid>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("vip-1", "Vip_One", "vip_one"), new("vip-2", "Vip_Two", "vip_two")],
                        NextCursor: null,
                        Total: 0
                    )
                )
            );
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "vip",
            cursor: null,
            CancellationToken.None
        );

        PaginatedResponse<CommunityController.CommunityUserDto> body =
            (PaginatedResponse<CommunityController.CommunityUserDto>)
                ((OkObjectResult)result).Value!;
        body.Data.Select(member => (member.Id, member.IsBanned))
            .Should()
            .Equal(("vip-1", true), ("vip-2", false));
    }

    [Fact]
    public async Task ListMembers_vip_puts_the_newest_seen_first_though_twitch_names_them_on_its_last_page()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        DateTime now = DateTime.UtcNow;
        AddProfile(db, "v1", 1, now.AddDays(-9), now.AddDays(-5), "Zed");
        AddProfile(db, "v5", 1, now.AddDays(-9), now.AddHours(-1), "Amy");
        await db.SaveChangesAsync();
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: TwoVipPages()
        );

        IActionResult bySeen = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 2 },
            role: "vip",
            cursor: null,
            CancellationToken.None
        );
        IActionResult byNameDown = await controller.ListMembers(
            Broadcaster.ToString(),
            new()
            {
                Take = 2,
                Sort = "name",
                Order = "desc",
            },
            role: "vip",
            cursor: null,
            CancellationToken.None
        );

        Data(bySeen).Select(m => m.Id).Should().Equal("v5", "v1");
        // v2, v3 and v4 have no record here, so Twitch's own name orders them.
        Data(byNameDown).Select(m => m.Id).Should().Equal("v1", "v4");
    }

    [Fact]
    public async Task ListMembers_new_role_lists_everyone_first_seen_lately_and_counts_only_them()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        DateTime now = DateTime.UtcNow;
        AddProfile(db, "old-1", 1, now.AddDays(-200), now.AddHours(-1));
        AddProfile(db, "old-2", 1, now.AddDays(-91), now.AddHours(-2));
        AddProfile(db, "new-1", 1, now.AddDays(-89), now.AddDays(-3));
        AddProfile(db, "new-2", 1, now.AddDays(-9), now.AddDays(-4));
        await db.SaveChangesAsync();
        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 1 },
            role: "new",
            cursor: null,
            CancellationToken.None
        );

        PaginatedResponse<CommunityController.CommunityUserDto> body = Page(result);
        body.Data.Select(m => m.Id).Should().Equal("new-1");
        body.Total.Should().Be(2);
        body.NextPage.Should().Be(2);
    }

    [Fact]
    public async Task ListMembers_vip_total_is_the_real_vip_count_though_helix_sends_no_total()
    {
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>(),
            moderators: TwoVipPages()
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 3 },
            role: "vip",
            cursor: null,
            CancellationToken.None
        );

        PaginatedResponse<CommunityController.CommunityUserDto> body = Page(result);
        body.Data.Select(m => m.Id).Should().Equal("v1", "v2", "v3");
        body.Total.Should().Be(5);
        body.HasMore.Should().BeTrue();
        body.NextPage.Should().Be(2);
    }

    [Fact]
    public async Task ListMembers_vip_page_two_by_page_number_returns_the_second_helix_page()
    {
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>(),
            moderators: TwoVipPages()
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Page = 2, Take = 3 },
            role: "vip",
            cursor: null,
            CancellationToken.None
        );

        PaginatedResponse<CommunityController.CommunityUserDto> body = Page(result);
        body.Data.Select(m => m.Id).Should().Equal("v4", "v5");
        body.Total.Should().Be(5);
        body.HasMore.Should().BeFalse();
        body.NextPage.Should().BeNull();
        body.NextCursor.Should().BeNull();
    }

    private static PaginatedResponse<CommunityController.CommunityUserDto> Page(
        IActionResult result
    )
    {
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        return (PaginatedResponse<CommunityController.CommunityUserDto>)ok.Value!;
    }

    private static ITwitchModeratorsApi TwoVipPages()
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsAsync(
                Arg.Any<Guid>(),
                Arg.Is<TwitchPageRequest>(p => p.After == null),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("v1", "V1", "v1"), new("v2", "V2", "v2"), new("v3", "V3", "v3")],
                        NextCursor: "page-2",
                        Total: 0
                    )
                )
            );
        moderators
            .GetVipsAsync(
                Arg.Any<Guid>(),
                Arg.Is<TwitchPageRequest>(p => p.After == "page-2"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("v4", "V4", "v4"), new("v5", "V5", "v5")],
                        NextCursor: null,
                        Total: 0
                    )
                )
            );
        return moderators;
    }

    [Fact]
    public async Task GetStats_counts_vips_across_every_twitch_page()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsAsync(
                Arg.Any<Guid>(),
                Arg.Is<TwitchPageRequest>(p => p.After == null),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("v1", "V1", "v1"), new("v2", "V2", "v2"), new("v3", "V3", "v3")],
                        NextCursor: "page-2",
                        Total: 0
                    )
                )
            );
        moderators
            .GetVipsAsync(
                Arg.Any<Guid>(),
                Arg.Is<TwitchPageRequest>(p => p.After == "page-2"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("v4", "V4", "v4"), new("v5", "V5", "v5")],
                        NextCursor: null,
                        Total: 0
                    )
                )
            );

        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelFollowerCountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(11));
        ITwitchSubscriptionsApi subscriptions = Substitute.For<ITwitchSubscriptionsApi>();
        subscriptions
            .GetSubscriberCountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(7));

        CommunityController controller = Build(
            db,
            channels,
            moderators: moderators,
            subscriptions: subscriptions
        );

        IActionResult result = await controller.GetStats(
            Broadcaster.ToString(),
            CancellationToken.None
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<CommunityController.CommunityStatsDto> body =
            (StatusResponseDto<CommunityController.CommunityStatsDto>)ok.Value!;
        body.Data!.Vips.Should().Be(5);
    }

    private static ITwitchSubscriptionsApi SubscribersApi(
        params TwitchBroadcasterSubscription[] subscriptions
    )
    {
        ITwitchSubscriptionsApi api = Substitute.For<ITwitchSubscriptionsApi>();
        api.GetBroadcasterSubscriptionsAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>?>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBroadcasterSubscription>(
                        subscriptions,
                        NextCursor: null,
                        Total: subscriptions.Length
                    )
                )
            );
        return api;
    }

    private static TwitchBroadcasterSubscription Sub(
        string userId,
        string login,
        bool isGift,
        string gifterName = ""
    ) =>
        new(
            "b-1",
            "broadcaster",
            "Broadcaster",
            isGift ? "gifter-id" : "",
            isGift ? gifterName.ToLowerInvariant() : "",
            gifterName,
            isGift,
            "Tier 1",
            "1000",
            userId,
            login,
            login
        );

    [Fact]
    public async Task ListMembers_subscriber_role_answers_an_error_when_twitch_cannot_answer()
    {
        // Build's default subscriptions fake fails with "no token".
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>()
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "subscriber",
            cursor: null,
            CancellationToken.None
        );

        result.Should().BeAssignableTo<ObjectResult>().Which.StatusCode.Should().BeGreaterThan(399);
    }

    [Fact]
    public async Task ListMembers_subscriber_role_lists_twitch_subscribers_with_gifted_flag_and_gifter()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        db.Users.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "sub-1",
                Username = "paid_sub",
                UsernameNormalized = "paid_sub",
                DisplayName = "Paid_Sub",
            }
        );
        await db.SaveChangesAsync();

        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            subscriptions: SubscribersApi(
                Sub("sub-1", "paid_sub", isGift: false),
                Sub("sub-2", "lucky_one", isGift: true, gifterName: "Generous")
            )
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "subscriber",
            cursor: null,
            CancellationToken.None
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        PaginatedResponse<CommunityController.CommunityUserDto> body =
            (PaginatedResponse<CommunityController.CommunityUserDto>)ok.Value!;
        body.Total.Should().Be(2);
        body.HasMore.Should().BeFalse();

        CommunityController.CommunityUserDto paid = body.Data.Single(m => m.Id == "sub-1");
        paid.TrustLevel.Should().Be("subscriber");
        paid.Gifted.Should().BeFalse();
        paid.Gifter.Should().BeNull();
        paid.DisplayName.Should().Be("Paid_Sub");

        CommunityController.CommunityUserDto gifted = body.Data.Single(m => m.Id == "sub-2");
        gifted.Gifted.Should().BeTrue();
        gifted.Gifter.Should().Be("Generous");
        gifted.Username.Should().Be("lucky_one");
    }

    [Fact]
    public async Task ListMembers_regular_role_lists_only_viewers_with_enough_messages_over_enough_days()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        DateTime now = DateTime.UtcNow;
        AddProfile(db, "reg-yes", 80, now.AddDays(-90), now.AddDays(-1));
        AddProfile(db, "reg-new", 80, now.AddDays(-3), now.AddDays(-1));
        AddProfile(db, "reg-quiet", 4, now.AddDays(-90), now.AddDays(-1));
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "regular",
            cursor: null,
            CancellationToken.None
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        PaginatedResponse<CommunityController.CommunityUserDto> body =
            (PaginatedResponse<CommunityController.CommunityUserDto>)ok.Value!;
        body.Data.Select(m => m.Id).Should().Equal("reg-yes");
        body.Total.Should().Be(1);
        body.Data.Single().TrustLevel.Should().Be("regular");
    }

    [Fact]
    public async Task ListMembers_sort_name_orders_alphabetically_and_default_orders_by_last_seen()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        DateTime now = DateTime.UtcNow;
        AddProfile(db, "u-zed", 1, now.AddDays(-9), now.AddHours(-1), "Zed");
        AddProfile(db, "u-amy", 1, now.AddDays(-9), now.AddDays(-5), "amy");
        AddProfile(db, "u-bob", 1, now.AddDays(-9), now.AddDays(-2), "Bob");
        await db.SaveChangesAsync();
        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult byNameResult = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25, Sort = "name" },
            role: null,
            cursor: null,
            CancellationToken.None
        );
        IActionResult bySeenResult = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        Data(byNameResult).Select(m => m.Id).Should().Equal("u-amy", "u-bob", "u-zed");
        Data(bySeenResult).Select(m => m.Id).Should().Equal("u-zed", "u-bob", "u-amy");
    }

    [Theory]
    [InlineData("name", "asc", new[] { "u-amy", "u-bob", "u-zed" })]
    [InlineData("name", "desc", new[] { "u-zed", "u-bob", "u-amy" })]
    [InlineData("last_seen", "desc", new[] { "u-amy", "u-zed", "u-bob" })]
    [InlineData(null, "asc", new[] { "u-bob", "u-zed", "u-amy" })]
    public async Task ListMembers_honors_the_sort_direction(
        string? sort,
        string order,
        string[] expectedIds
    )
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        DateTime now = DateTime.UtcNow;
        AddProfile(db, "u-zed", 1, now.AddDays(-9), now.AddDays(-2), "Zed");
        AddProfile(db, "u-amy", 1, now.AddDays(-9), now.AddHours(-1), "amy");
        AddProfile(db, "u-bob", 1, now.AddDays(-9), now.AddDays(-5), "Bob");
        await db.SaveChangesAsync();
        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new()
            {
                Take = 25,
                Sort = sort,
                Order = order,
            },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        Data(result).Select(m => m.Id).Should().Equal(expectedIds);
    }

    [Fact]
    public async Task ListMembers_rejects_an_unknown_sort()
    {
        CommunityController controller = Build(
            CommunityControllerTestDbContext.New(),
            Substitute.For<ITwitchChannelsApi>()
        );

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25, Sort = "bogus" },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetUserDetail_reports_subscription_with_gifter_from_twitch()
    {
        ITwitchSubscriptionsApi subscriptions = Substitute.For<ITwitchSubscriptionsApi>();
        subscriptions
            .GetBroadcasterSubscriptionsAsync(
                Broadcaster,
                Arg.Is<IReadOnlyList<string>?>(l =>
                    l != null && l.Count == 1 && l[0] == "twitch-555"
                ),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchBroadcasterSubscription>(
                        [Sub("twitch-555", "some_viewer", isGift: true, gifterName: "Generous")],
                        null,
                        1
                    )
                )
            );

        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));

        CommunityController.UserDetailDto detail = await DetailAsync(moderators, subscriptions);

        detail.IsSubscriber.Should().BeTrue();
        detail.Gifted.Should().BeTrue();
        detail.Gifter.Should().Be("Generous");
    }

    private static void AddProfile(
        CommunityControllerTestDbContext db,
        string twitchId,
        long messages,
        DateTime firstSeen,
        DateTime lastSeen,
        string? name = null
    )
    {
        Guid person = AddUser(
            db,
            twitchId,
            (name ?? twitchId).ToLowerInvariant(),
            name ?? twitchId
        );
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = person,
                ViewerTwitchUserId = twitchId,
                TotalMessages = messages,
                FirstSeenAt = firstSeen,
                LastSeenAt = lastSeen,
            }
        );
    }

    private static List<CommunityController.CommunityUserDto> Data(IActionResult result)
    {
        result.Should().BeOfType<OkObjectResult>();
        OkObjectResult ok = (OkObjectResult)result;
        PaginatedResponse<CommunityController.CommunityUserDto> body =
            (PaginatedResponse<CommunityController.CommunityUserDto>)ok.Value!;
        return [.. body.Data];
    }

    [Fact]
    public async Task SearchViewers_returns_only_channel_viewers_whose_name_matches_the_query()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        // Two channel viewers whose names match "ali": alice is seen via a chat message in this channel,
        // alicia via a tracked ViewerProfile in this channel — both must surface.
        AddUser(db, "twitch-1", "alice", "Alice");
        AddChat(db, "twitch-1");
        Guid alicia = AddUser(db, "twitch-2", "alicia", "Alicia");
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = alicia,
                ViewerTwitchUserId = "twitch-2",
                TotalMessages = 3,
            }
        );

        // A channel viewer whose name does NOT match the query — excluded by the filter.
        AddUser(db, "twitch-3", "bob", "Bob");
        AddChat(db, "twitch-3");

        // A name-matching user with NO activity in this channel — excluded (not a viewer here).
        AddUser(db, "twitch-4", "alien", "Alien");

        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.SearchViewers(
            Broadcaster.ToString(),
            q: "ali",
            limit: 20,
            scope: null,
            CancellationToken.None
        );

        List<CommunityController.ViewerOptionDto> options = SearchData(result);

        // The consequence: exactly the two in-channel, name-matching viewers — keyed by Twitch user id.
        options.Select(o => o.Id).Should().BeEquivalentTo(["twitch-1", "twitch-2"]);

        CommunityController.ViewerOptionDto alice = options.Single(o => o.Id == "twitch-1");
        alice.Label.Should().Be("Alice"); // label = display name
        alice.SubLabel.Should().Be("alice"); // subLabel = username

        // bob is in-channel but name-mismatched; alien matches the name but has no channel activity.
        options.Should().NotContain(o => o.Id == "twitch-3" || o.Id == "twitch-4");
    }

    [Fact]
    public async Task SearchViewers_respects_the_limit()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        for (int i = 0; i < 5; i++)
        {
            string twitchId = $"twitch-{i}";
            AddUser(db, twitchId, $"streamfan{i}", $"StreamFan{i}");
            AddChat(db, twitchId);
        }
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.SearchViewers(
            Broadcaster.ToString(),
            q: "streamfan",
            limit: 2,
            scope: null,
            CancellationToken.None
        );

        // Five viewers match the query; the limit caps the result at two.
        SearchData(result).Should().HaveCount(2);
    }

    [Fact]
    public async Task SearchViewers_scope_all_returns_a_user_who_never_chatted_here_with_in_channel_false()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        AddUser(db, "twitch-1", "alice", "Alice");
        AddChat(db, "twitch-1");
        // Known to the bot from another channel only: no chat and no profile in THIS channel.
        AddUser(db, "twitch-2", "alien", "Alien");
        db.Users.Local.Single(u => u.TwitchUserId == "twitch-2").ProfileImageUrl =
            "https://img.example/alien.png";
        // A row without a Twitch id is not a Twitch person and must never be offered.
        db.Users.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = null,
                Username = "kickonly",
                UsernameNormalized = "kickonly",
                DisplayName = "KickOnly",
            }
        );
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        List<CommunityController.ViewerOptionDto> options = SearchData(
            await controller.SearchViewers(
                Broadcaster.ToString(),
                q: null,
                limit: 20,
                scope: "all",
                CancellationToken.None
            )
        );

        options.Select(o => o.Id).Should().BeEquivalentTo(["twitch-1", "twitch-2"]);
        options.Single(o => o.Id == "twitch-1").InChannel.Should().BeTrue();
        CommunityController.ViewerOptionDto alien = options.Single(o => o.Id == "twitch-2");
        alien.InChannel.Should().BeFalse();
        alien.ImageUrl.Should().Be("https://img.example/alien.png");
        alien.Label.Should().Be("Alien");
        alien.SubLabel.Should().Be("alien");
    }

    [Fact]
    public async Task SearchViewers_scope_channel_still_excludes_a_user_who_never_chatted_here()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        AddUser(db, "twitch-1", "alice", "Alice");
        AddChat(db, "twitch-1");
        AddUser(db, "twitch-2", "alien", "Alien");
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        foreach (string? scope in new[] { null, "channel" })
        {
            List<CommunityController.ViewerOptionDto> options = SearchData(
                await controller.SearchViewers(
                    Broadcaster.ToString(),
                    q: null,
                    limit: 20,
                    scope: scope,
                    CancellationToken.None
                )
            );
            options.Select(o => o.Id).Should().Equal("twitch-1");
            options.Single().InChannel.Should().BeTrue();
        }
    }

    [Fact]
    public async Task SearchViewers_scope_all_marks_a_viewer_profile_holder_as_in_channel_and_leaks_no_other_data()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        Guid alicia = AddUser(db, "twitch-2", "alicia", "Alicia");
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = alicia,
                ViewerTwitchUserId = "twitch-2",
                TotalMessages = 3,
            }
        );
        // Chatted only in ANOTHER channel.
        AddUser(db, "twitch-3", "bob", "Bob");
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                BroadcasterId = Guid.CreateVersion7(),
                UserId = "twitch-3",
                Username = "bob",
                DisplayName = "Bob",
                UserType = "viewer",
                Message = "secret elsewhere",
            }
        );
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        List<CommunityController.ViewerOptionDto> options = SearchData(
            await controller.SearchViewers(
                Broadcaster.ToString(),
                q: null,
                limit: 20,
                scope: "all",
                CancellationToken.None
            )
        );

        options.Single(o => o.Id == "twitch-2").InChannel.Should().BeTrue();
        options.Single(o => o.Id == "twitch-3").InChannel.Should().BeFalse();

        // Public identity only: the option type carries nothing but these six members.
        typeof(CommunityController.ViewerOptionDto)
            .GetProperties()
            .Select(p => p.Name)
            .Should()
            .BeEquivalentTo(["Id", "Label", "SubLabel", "ImageUrl", "InChannel", "Platform"]);
    }

    [Theory]
    [InlineData(40, new[] { "kick:55", "twitch:55" })]
    [InlineData(10, new[] { "twitch:55" })]
    public async Task SearchViewers_scope_all_keeps_one_name_on_two_platforms_apart_and_shows_the_kick_stranger_only_to_who_gives_roles(
        int callerLevel,
        string[] expected
    )
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "55", "crumb_tv", "crumb_tv");
        Guid onKick = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = onKick,
                Platform = "kick",
                Username = "crumb_tv",
                UsernameNormalized = "crumb_tv",
                DisplayName = "crumb_tv",
            }
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = onKick,
                Provider = "kick",
                ProviderUserId = "55",
                ProviderUsername = "crumb_tv",
                IsPrimary = true,
            }
        );
        await db.SaveChangesAsync();

        Guid caller = Guid.CreateVersion7();
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(caller.ToString());
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(caller, Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(callerLevel));
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .GetEffectiveLevelAsync(Broadcaster, "roles:manage", Arg.Any<CancellationToken>())
            .Returns(Result.Success(40));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            currentUser: currentUser,
            roles: roles,
            authorization: authorization
        );

        List<CommunityController.ViewerOptionDto> options = SearchData(
            await controller.SearchViewers(
                Broadcaster.ToString(),
                q: "crumb",
                limit: 20,
                scope: "all",
                CancellationToken.None
            )
        );

        options.Select(o => $"{o.Platform}:{o.Id}").Should().Equal(expected);
    }

    [Fact]
    public async Task SearchViewers_rejects_an_unknown_scope()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.SearchViewers(
            Broadcaster.ToString(),
            q: null,
            limit: 20,
            scope: "everything",
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task LookupPlatformViewer_saves_the_found_account_through_the_user_upsert_path()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<TwitchUser>>([
                    new TwitchUser(
                        "9001",
                        "twrtlebeach",
                        "TwrtleBeach",
                        "",
                        "",
                        "",
                        "https://img.example/twrtle.png",
                        "",
                        0,
                        DateTimeOffset.UnixEpoch
                    ),
                ])
            );
        IUserService userService = SavingUserService();
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users,
            userService: userService
        );

        IActionResult result = await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login: "twrtlebeach",
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        await userService
            .Received(1)
            .UpsertTwitchProfileAsync(
                "9001",
                "twrtlebeach",
                "TwrtleBeach",
                "https://img.example/twrtle.png",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task LookupPlatformViewer_saves_nothing_when_twitch_fails()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<IReadOnlyList<TwitchUser>>(
                    "Twitch is down",
                    TwitchErrorCodes.TwitchError
                )
            );
        IUserService userService = Substitute.For<IUserService>();
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users,
            userService: userService
        );

        await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login: "twrtlebeach",
            CancellationToken.None
        );

        await userService
            .DidNotReceiveWithAnyArgs()
            .UpsertTwitchProfileAsync(default!, default!, default!, default);
        (await db.Users.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task LookupPlatformViewer_returns_the_twitch_account_for_a_login_the_bot_never_saw()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        DateTimeOffset created = new(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);
        users
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "twrtlebeach"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<TwitchUser>>([
                    new TwitchUser(
                        "9001",
                        "twrtlebeach",
                        "TwrtleBeach",
                        "",
                        "",
                        "",
                        "https://img.example/twrtle.png",
                        "",
                        0,
                        created
                    ),
                ])
            );
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users,
            userService: SavingUserService()
        );

        // Mixed case and a leading @ are normalised before Helix is asked.
        IActionResult result = await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login: "@TwrtleBeach",
            CancellationToken.None
        );

        StatusResponseDto<CommunityController.PlatformViewerDto> body = result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<CommunityController.PlatformViewerDto>>()
            .Subject;
        body.Data!.Id.Should().Be("9001"); // the platform id a ban / timeout keys on
        body.Data.Login.Should().Be("twrtlebeach");
        body.Data.DisplayName.Should().Be("TwrtleBeach");
        body.Data.ProfileImageUrl.Should().Be("https://img.example/twrtle.png");
        body.Data.CreatedAt.Should().Be(created);
    }

    [Fact]
    public async Task LookupPlatformViewer_says_not_found_when_the_login_does_not_exist_on_twitch()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users
        );

        IActionResult result = await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login: "nobodyherexyz",
            CancellationToken.None
        );

        NotFoundObjectResult notFound = result.Should().BeOfType<NotFoundObjectResult>().Subject;
        notFound
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Which.Code.Should()
            .Be("TWITCH_USER_NOT_FOUND");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("bad-dash")]
    [InlineData("waytoolongloginnamethatexceedstwentyfive")]
    public async Task LookupPlatformViewer_rejects_a_malformed_login_without_calling_twitch(
        string login
    )
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users
        );

        IActionResult result = await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login,
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>();
        await users
            .DidNotReceive()
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LookupPlatformViewer_does_not_claim_not_found_when_twitch_itself_fails()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<IReadOnlyList<TwitchUser>>(
                    "Twitch is down",
                    TwitchErrorCodes.TwitchError
                )
            );
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            users: users
        );

        IActionResult result = await controller.LookupPlatformViewer(
            Broadcaster.ToString(),
            login: "twrtlebeach",
            CancellationToken.None
        );

        result.Should().NotBeOfType<OkObjectResult>().And.NotBeOfType<NotFoundObjectResult>();
    }

    private static IUserService SavingUserService()
    {
        IUserService userService = Substitute.For<IUserService>();
        userService
            .UpsertTwitchProfileAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new UserDto(
                        Guid.CreateVersion7().ToString(),
                        call.ArgAt<string>(1),
                        call.ArgAt<string>(2),
                        call.ArgAt<string?>(3),
                        null,
                        DateTime.UtcNow,
                        DateTime.UtcNow
                    )
                )
            );
        return userService;
    }

    private static Guid AddUser(
        CommunityControllerTestDbContext db,
        string twitchId,
        string username,
        string displayName
    )
    {
        Guid userId = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = userId,
                TwitchUserId = twitchId,
                Username = username,
                UsernameNormalized = username,
                DisplayName = displayName,
            }
        );

        return userId;
    }

    private static void AddChat(
        CommunityControllerTestDbContext db,
        string twitchId,
        DateTime? createdAt = null
    ) =>
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                CreatedAt = createdAt ?? DateTime.UtcNow,
                BroadcasterId = Broadcaster,
                UserId = twitchId,
                Username = twitchId,
                DisplayName = twitchId,
                UserType = "viewer",
                Message = "hi",
            }
        );

    private static List<CommunityController.ViewerOptionDto> SearchData(IActionResult result)
    {
        result.Should().BeOfType<OkObjectResult>();
        OkObjectResult ok = (OkObjectResult)result;
        StatusResponseDto<List<CommunityController.ViewerOptionDto>> body =
            (StatusResponseDto<List<CommunityController.ViewerOptionDto>>)ok.Value!;
        return body.Data!;
    }

    /// <summary>
    /// Proves the fix for S-COMMUNITYCONTROLLER-BAN-RESULT: when the underlying Twitch ban call fails,
    /// <see cref="CommunityController.BanUser"/> must surface that failure to the caller instead of
    /// discarding the <c>Result</c> and returning 204 regardless.
    /// </summary>
    [Theory]
    [InlineData("VALIDATION_FAILED", 400)]
    [InlineData("CANNOT_MODERATE_BOT", 403)]
    [InlineData("CANNOT_MODERATE_BROADCASTER", 403)]
    [InlineData("CANNOT_MODERATE_MODERATOR", 403)]
    public async Task BanUser_surfaces_a_twitch_moderation_failure_instead_of_a_blanket_success(
        string errorCode,
        int status
    )
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        await db.SaveChangesAsync();

        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                "twitch-777",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<ModerationActionResult>("the ban was refused", errorCode));
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(Guid.CreateVersion7().ToString());

        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            currentUser: currentUser,
            moderationService: moderation
        );

        IActionResult result = await controller.BanUser(
            Broadcaster.ToString(),
            "twitch-777",
            new CommunityController.BanRequest("spamming"),
            CancellationToken.None
        );

        // The consequence of the fix: the caller sees the real failure, not 204 No Content.
        ObjectResult failure = result.Should().BeAssignableTo<ObjectResult>().Which;
        failure.StatusCode.Should().Be(status);

        // No local ban record is written when the upstream ban never happened.
        (
            await db.Configurations.AnyAsync(c =>
                c.BroadcasterId == Broadcaster && c.Key == "ban:twitch-777"
            )
        )
            .Should()
            .BeFalse();
    }

    /// <summary>
    /// Proves the fix for S-COMMUNITYCONTROLLER-BAN-RESULT: when the underlying Twitch unban call fails,
    /// <see cref="CommunityController.UnbanUser"/> must surface that failure instead of returning 204
    /// and silently clearing the local ban record anyway.
    /// </summary>
    [Fact]
    public async Task UnbanUser_surfaces_a_twitch_moderation_failure_instead_of_a_blanket_success()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        db.Configurations.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Key = "ban:twitch-777",
                Value = "{}",
            }
        );
        await db.SaveChangesAsync();

        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .UnbanAsync(
                Broadcaster.ToString(),
                Arg.Any<Guid>(),
                "twitch-777",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<ModerationActionResult>("target user is not banned", "NOT_FOUND")
            );
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(Guid.CreateVersion7().ToString());

        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            currentUser: currentUser,
            moderationService: moderation
        );

        IActionResult result = await controller.UnbanUser(
            Broadcaster.ToString(),
            "twitch-777",
            CancellationToken.None
        );

        // The consequence of the fix: the caller sees the real failure, not 204 No Content.
        ObjectResult failure = result.Should().BeAssignableTo<ObjectResult>().Which;
        failure.StatusCode.Should().Be(404);

        // The local ban record survives the failed unban — it was never cleared.
        (
            await db.Configurations.AnyAsync(c =>
                c.BroadcasterId == Broadcaster && c.Key == "ban:twitch-777"
            )
        )
            .Should()
            .BeTrue();
    }

    /// <summary>
    /// S-OBS-05: the Moderation page's ban list must be scoped to the channel the caller resolved (the
    /// active channel-switch selection), never bleed in another tenant's rows. Two channels each carry
    /// their own "ban:" <see cref="ConfigEntity"/> row; resolving channel A's bans must return exactly A's
    /// entry and never B's — proving <see cref="CommunityController.GetBans"/>'s explicit
    /// <c>BroadcasterId == broadcasterId</c> filter actually holds end-to-end (this endpoint had zero
    /// direct test coverage before this slice).
    /// </summary>
    [Fact]
    public async Task GetBans_returns_only_the_resolved_tenants_ban_not_another_channels()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();

        Guid channelA = Guid.CreateVersion7();
        Guid channelB = Guid.CreateVersion7();

        db.Configurations.Add(
            new()
            {
                BroadcasterId = channelA,
                Key = "ban:twitch-a-target",
                Value = BanEntryJson("twitch-a-target", "banned_in_a"),
            }
        );
        db.Configurations.Add(
            new()
            {
                BroadcasterId = channelB,
                Key = "ban:twitch-b-target",
                Value = BanEntryJson("twitch-b-target", "banned_in_b"),
            }
        );
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.GetBans(
            channelA.ToString(),
            new() { Take = 25 },
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        PaginatedResponse<CommunityController.CommunityBannedUserDto> body =
            (PaginatedResponse<CommunityController.CommunityBannedUserDto>)
                ((OkObjectResult)result).Value!;

        // The consequence of correct tenant scoping: channel A's ban shows, channel B's never does — a
        // reversed BroadcasterId or a missing filter would leak B's row into A's list (or vice versa).
        body.Data.Select(b => b.Id).Should().BeEquivalentTo(["twitch-a-target"]);
        body.Data.Should().NotContain(b => b.Id == "twitch-b-target");
    }

    [Fact]
    public async Task GetUserDetail_finds_the_person_by_the_internal_user_id_that_the_activity_feed_carries()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        Guid internalId = Guid.CreateVersion7();
        db.Users.Add(
            new()
            {
                Id = internalId,
                TwitchUserId = "twitch-777",
                Username = "feed_viewer",
                UsernameNormalized = "feed_viewer",
                DisplayName = "Feed_Viewer",
            }
        );
        await db.SaveChangesAsync();
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            internalId.ToString(),
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        CommunityController.UserDetailDto detail = (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
        detail.Id.Should().Be("twitch-777");
        detail.InternalUserId.Should().Be(internalId);
        await moderators
            .Received()
            .GetModeratorsByUserIdAsync(
                Broadcaster,
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "twitch-777"),
                Arg.Any<CancellationToken>()
            );
    }

    private static async Task<CommunityController.UserDetailDto> DetailAsync(
        ITwitchModeratorsApi moderators,
        ITwitchSubscriptionsApi? subscriptions = null
    )
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        db.Users.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = "twitch-555",
                Username = "some_viewer",
                UsernameNormalized = "some_viewer",
                DisplayName = "Some_Viewer",
            }
        );
        await db.SaveChangesAsync();

        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators,
            subscriptions: subscriptions
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            "twitch-555",
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        return (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
    }

    [Fact]
    public async Task GetUserDetail_says_vip_true_and_moderator_false_when_twitch_lists_only_the_vip_role()
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Broadcaster,
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "twitch-555"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchVip>(
                        [new("twitch-555", "Some_Viewer", "some_viewer")],
                        null,
                        1
                    )
                )
            );
        moderators
            .GetModeratorsByUserIdAsync(
                Broadcaster,
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "twitch-555"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));

        CommunityController.UserDetailDto detail = await DetailAsync(moderators);

        detail.IsVip.Should().BeTrue();
        detail.IsModerator.Should().BeFalse();
    }

    [Fact]
    public async Task GetUserDetail_says_vip_false_and_moderator_true_when_twitch_lists_only_the_moderator_role()
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchModerator>(
                        [new("twitch-555", "some_viewer", "Some_Viewer")],
                        null,
                        1
                    )
                )
            );

        CommunityController.UserDetailDto detail = await DetailAsync(moderators);

        detail.IsVip.Should().BeFalse();
        detail.IsModerator.Should().BeTrue();
    }

    [Fact]
    public async Task GetUserDetail_says_null_for_both_roles_when_twitch_cannot_answer()
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchPage<TwitchVip>>("no scope", TwitchErrorCodes.MissingScope)
            );
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchPage<TwitchModerator>>(
                    "twitch down",
                    TwitchErrorCodes.NotFound
                )
            );

        CommunityController.UserDetailDto detail = await DetailAsync(moderators);

        detail.IsVip.Should().BeNull();
        detail.IsModerator.Should().BeNull();
    }

    [Theory]
    [InlineData("artist-badge", true)]
    [InlineData("subscriber", false)]
    public async Task GetUserDetail_says_artist_from_the_badges_of_the_newest_chat_message(
        string badgeSetId,
        bool expected
    )
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-555", "some_viewer", "Some_Viewer");
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                CreatedAt = DateTime.UtcNow.AddDays(-3),
                BroadcasterId = Broadcaster,
                UserId = "twitch-555",
                Username = "some_viewer",
                DisplayName = "Some_Viewer",
                UserType = "viewer",
                Message = "old, with the badge",
                Badges = [new("artist-badge", "1")],
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                CreatedAt = DateTime.UtcNow,
                BroadcasterId = Broadcaster,
                UserId = "twitch-555",
                Username = "some_viewer",
                DisplayName = "Some_Viewer",
                UserType = "viewer",
                Message = "newest",
                Badges = [new(badgeSetId, "1")],
            }
        );
        await db.SaveChangesAsync();
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            "twitch-555",
            CancellationToken.None
        );

        CommunityController.UserDetailDto detail = (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
        detail.IsArtist.Should().Be(expected);
    }

    [Fact]
    public async Task GetUserDetail_says_null_artist_for_a_person_with_no_chat_message()
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));

        CommunityController.UserDetailDto detail = await DetailAsync(moderators);

        detail.IsArtist.Should().BeNull();
    }

    private static readonly DateTime OldChatAt = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PresenceAt = new(2026, 10, 13, 20, 0, 0, DateTimeKind.Utc);

    private static void AddProfile(
        CommunityControllerTestDbContext db,
        string twitchId,
        DateTime lastSeenAt
    ) =>
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                ViewerUserId = db.Users.Local.Single(user => user.TwitchUserId == twitchId).Id,
                ViewerTwitchUserId = twitchId,
                LastSeenAt = lastSeenAt,
            }
        );

    [Fact]
    public async Task ListMembers_all_lists_a_silent_present_chatter_with_the_presence_date_as_last_seen()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddProfile(db, "twitch-kana", PresenceAt);
        AddUser(db, "twitch-talker", "talker", "Talker");
        AddChat(db, "twitch-talker", OldChatAt);
        AddProfile(db, "twitch-talker", PresenceAt);
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        List<CommunityController.CommunityUserDto> members = Data(result);

        CommunityController.CommunityUserDto silent = members.Single(m => m.Id == "twitch-kana");
        silent.MessageCount.Should().Be(0);
        silent.LastSeen.Should().Be(PresenceAt);

        // Chat and presence both exist: the newer one wins.
        members.Single(m => m.Id == "twitch-talker").LastSeen.Should().Be(PresenceAt);
    }

    [Fact]
    public async Task ListMembers_all_lists_no_nameless_person_after_a_chat_clear_and_counts_only_typed_lines()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-talker", "talker", "Talker");
        AddChat(db, "twitch-talker", OldChatAt);
        db.ChatMessages.AddRange(
            Row("clear-1", userId: "", kind: "moderation", noticeType: "chat_clear"),
            Row("t-1", userId: "twitch-talker", kind: "moderation", noticeType: "chat_clear_user"),
            Row("b-1", userId: "twitch-bot", botReplyKind: BotReplyKinds.NeedToKnow)
        );
        await db.SaveChangesAsync();
        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        CommunityController.CommunityUserDto only = Data(result).Should().ContainSingle().Subject;
        only.Id.Should().Be("twitch-talker");
        only.MessageCount.Should().Be(1);
        only.LastSeen.Should().Be(OldChatAt);
    }

    private static ChatMessage Row(
        string id,
        string userId,
        string kind = "message",
        string? noticeType = null,
        string? botReplyKind = null
    ) =>
        new()
        {
            Id = id,
            CreatedAt = PresenceAt,
            BroadcasterId = Broadcaster,
            UserId = userId,
            Username = userId,
            DisplayName = userId,
            UserType = "viewer",
            Message = "",
            Kind = kind,
            NoticeType = noticeType,
            BotReplyKind = botReplyKind,
        };

    [Fact]
    public async Task ListMembers_keeps_the_chat_date_when_it_is_newer_than_the_profile_stamp()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-aaoa", "aaoa", "Aaoa");
        AddChat(db, "twitch-aaoa", PresenceAt);
        AddProfile(db, "twitch-aaoa", OldChatAt);
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        Data(result).Single(m => m.Id == "twitch-aaoa").LastSeen.Should().Be(PresenceAt);
    }

    [Fact]
    public async Task ListMembers_all_lists_the_most_recently_seen_first_and_the_never_seen_last()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-a-mod", "amod", "AMod");
        Guid modUserId = db.Users.Local.Single().Id;
        db.ChannelModerators.Add(new() { ChannelId = Broadcaster, UserId = modUserId });
        AddUser(db, "twitch-b-old", "old", "Old");
        AddChat(db, "twitch-b-old", OldChatAt);
        AddUser(db, "twitch-c-kana", "kana", "Kana");
        AddProfile(db, "twitch-c-kana", PresenceAt);
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: null,
            cursor: null,
            CancellationToken.None
        );

        Data(result)
            .Select(m => m.Id)
            .Should()
            .Equal("twitch-c-kana", "twitch-b-old", "twitch-a-mod");
    }

    [Fact]
    public async Task GetUserDetail_uses_the_presence_date_for_a_chatter_who_never_spoke()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddProfile(db, "twitch-kana", PresenceAt);
        await db.SaveChangesAsync();

        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            "twitch-kana",
            CancellationToken.None
        );

        CommunityController.UserDetailDto detail = (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
        detail.LastSeen.Should().Be(PresenceAt);
    }

    private static readonly DateTime StreamStartedAt = new(
        2026,
        10,
        15,
        18,
        0,
        0,
        DateTimeKind.Utc
    );

    private static void AddStream(
        CommunityControllerTestDbContext db,
        DateTime startedAt,
        DateTime? endedAt
    ) =>
        db.Streams.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                ChannelId = Broadcaster,
                StartedAt = new DateTimeOffset(startedAt, TimeSpan.Zero),
                EndedAt = endedAt is null ? null : new DateTimeOffset(endedAt.Value, TimeSpan.Zero),
            }
        );

    private static async Task<CommunityController.UserDetailDto> GetDetailAsync(
        CommunityControllerTestDbContext db,
        string twitchUserId
    )
    {
        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            twitchUserId,
            CancellationToken.None
        );

        return (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
    }

    [Fact]
    public async Task GetUserDetail_excludes_held_text_from_community_activity()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddChat(db, "twitch-kana", OldChatAt);
        DateTime heldAt = OldChatAt.AddSeconds(1);
        AddChat(db, "twitch-kana", heldAt);
        ChatMessage held = db.ChatMessages.Local.Single(m => m.CreatedAt == heldAt);
        held.Kind = "held";
        held.Message = "private held text";
        await db.SaveChangesAsync();

        CommunityController.UserDetailDto detail = await GetDetailAsync(db, "twitch-kana");

        detail.MessageCount.Should().Be(1);
        detail.RecentActivity.Select(a => a.Content).Should().NotContain("private held text");
    }

    [Fact]
    public async Task GetUserDetail_while_live_last_seen_is_the_last_activity_before_the_stream_started()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddChat(db, "twitch-kana", OldChatAt);
        AddChat(db, "twitch-kana", StreamStartedAt.AddMinutes(10));
        AddProfile(db, "twitch-kana", StreamStartedAt.AddMinutes(20));
        AddStream(db, StreamStartedAt, endedAt: null);
        await db.SaveChangesAsync();

        CommunityController.UserDetailDto detail = await GetDetailAsync(db, "twitch-kana");

        detail.LastSeen.Should().Be(OldChatAt);
    }

    [Fact]
    public async Task GetUserDetail_while_live_a_newcomer_with_only_current_stream_activity_has_no_last_seen()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddChat(db, "twitch-kana", StreamStartedAt.AddMinutes(10));
        AddProfile(db, "twitch-kana", StreamStartedAt.AddMinutes(20));
        AddStream(db, StreamStartedAt, endedAt: null);
        await db.SaveChangesAsync();

        CommunityController.UserDetailDto detail = await GetDetailAsync(db, "twitch-kana");

        detail.LastSeen.Should().BeNull();
    }

    [Fact]
    public async Task GetUserDetail_when_the_stream_has_ended_last_seen_is_the_newest_activity()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-kana", "kana", "Kana");
        AddChat(db, "twitch-kana", OldChatAt);
        AddChat(db, "twitch-kana", StreamStartedAt.AddMinutes(10));
        AddStream(db, StreamStartedAt, endedAt: StreamStartedAt.AddHours(2));
        await db.SaveChangesAsync();

        CommunityController.UserDetailDto detail = await GetDetailAsync(db, "twitch-kana");

        detail.LastSeen.Should().Be(StreamStartedAt.AddMinutes(10));
    }

    [Fact]
    public async Task ListMembers_moderator_never_seen_in_chat_has_no_first_or_last_seen()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-mod", "quietmod", "QuietMod");
        Guid modUserId = db.Users.Local.Single().Id;
        db.ChannelModerators.Add(new() { ChannelId = Broadcaster, UserId = modUserId });
        await db.SaveChangesAsync();

        CommunityController controller = Build(db, Substitute.For<ITwitchChannelsApi>());

        IActionResult result = await controller.ListMembers(
            Broadcaster.ToString(),
            new() { Take = 25 },
            role: "moderator",
            cursor: null,
            CancellationToken.None
        );

        CommunityController.CommunityUserDto mod = Data(result).Single(m => m.Id == "twitch-mod");
        mod.LastSeen.Should().BeNull();
        mod.FirstSeen.Should().BeNull();
    }

    [Fact]
    public async Task GetUserDetail_without_chat_or_presence_has_no_seen_dates()
    {
        CommunityControllerTestDbContext db = CommunityControllerTestDbContext.New();
        AddUser(db, "twitch-ghost", "ghost", "Ghost");
        await db.SaveChangesAsync();

        ITwitchModeratorsApi moderators = Substitute.For<ITwitchModeratorsApi>();
        moderators
            .GetVipsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchVip>([], null, 0)));
        moderators
            .GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchModerator>([], null, 0)));
        CommunityController controller = Build(
            db,
            Substitute.For<ITwitchChannelsApi>(),
            moderators: moderators
        );

        IActionResult result = await controller.GetUserDetail(
            Broadcaster.ToString(),
            "twitch-ghost",
            CancellationToken.None
        );

        CommunityController.UserDetailDto detail = (
            (StatusResponseDto<CommunityController.UserDetailDto>)((OkObjectResult)result).Value!
        ).Data!;
        detail.LastSeen.Should().BeNull();
        detail.FirstSeen.Should().BeNull();
    }

    private static string BanEntryJson(string userId, string bannedBy) =>
        $$"""
            {"userId":"{{userId}}","username":"{{userId}}","displayName":"{{userId}}","profileImageUrl":null,"reason":"spamming","bannedBy":"{{bannedBy}}","bannedAt":"2026-09-01T00:00:00Z"}
            """;
}
