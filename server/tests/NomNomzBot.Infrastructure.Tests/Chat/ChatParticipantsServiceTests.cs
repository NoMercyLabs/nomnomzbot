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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the chat participants list: each person lands in one group from stored data, every page is read, a
/// problem the streamer can fix is named, and one answer serves every dashboard for 30 seconds.
/// </summary>
public sealed class ChatParticipantsServiceTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();
    private const string StreamerTwitchId = "1000";

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly ITwitchChatAssetsApi _api = Substitute.For<ITwitchChatAssetsApi>();
    private readonly FakeTimeProvider _time = new(new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
    private readonly ChatParticipantsCache _cache;
    private readonly Guid _ownerUserId = Guid.CreateVersion7();

    public ChatParticipantsServiceTests()
    {
        _cache = new(_time);
        _db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = _ownerUserId,
                TwitchChannelId = StreamerTwitchId,
                Name = "kana",
                NameNormalized = "kana",
            }
        );
    }

    private ChatParticipantsService Sut() => new(_db, _api, _cache);

    private static TwitchChatter Chatter(string id, string login) => new(id, login, login);

    private void Answers(params TwitchChatter[] chatters) =>
        _api.GetChattersAsync(
                Broadcaster,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(new TwitchPage<TwitchChatter>(chatters, null, chatters.Length))
            );

    private void Fails(string code) =>
        _api.GetChattersAsync(
                Broadcaster,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPage<TwitchChatter>>("failed", code));

    private User Person(string twitchId, string login)
    {
        User user = new()
        {
            Id = Guid.CreateVersion7(),
            TwitchUserId = twitchId,
            Username = login,
            UsernameNormalized = login,
            DisplayName = login,
        };
        _db.Users.Add(user);
        return user;
    }

    private void Stands(User user, CommunityStanding standing, string? subTier = null) =>
        _db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                UserId = user.Id,
                Standing = standing,
                SubTier = subTier,
            }
        );

    private void Member(User user, ManagementRole role, MembershipSource source) =>
        _db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                UserId = user.Id,
                ManagementRole = role,
                Source = source,
            }
        );

    private async Task<ChatParticipantsDto> ReadAsync()
    {
        await _db.SaveChangesAsync();
        Result<ChatParticipantsDto> result = await Sut().GetAsync(Broadcaster);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    [Fact]
    public async Task Each_person_gets_the_highest_role_the_stored_data_gives()
    {
        Member(Person("1", "modbadge"), ManagementRole.Moderator, MembershipSource.TwitchBadge);
        Member(Person("2", "leadmod"), ManagementRole.LeadModerator, MembershipSource.TwitchBadge);
        Member(Person("3", "editor"), ManagementRole.Editor, MembershipSource.HelixEditors);
        Stands(Person("4", "modchat"), CommunityStanding.Moderator);
        User vip = Person("5", "vipsub");
        Stands(vip, CommunityStanding.Vip, "1000");
        Stands(Person("6", "artist"), CommunityStanding.Artist);
        Stands(Person("7", "subbed"), CommunityStanding.Subscriber);
        Stands(Person("8", "tiered"), CommunityStanding.Everyone, "2000");
        Person("9", "plain_bot");
        Answers(
            Chatter(StreamerTwitchId, "kana"),
            Chatter("1", "modbadge"),
            Chatter("2", "leadmod"),
            Chatter("3", "editor"),
            Chatter("4", "modchat"),
            Chatter("5", "vipsub"),
            Chatter("6", "artist"),
            Chatter("7", "subbed"),
            Chatter("8", "tiered"),
            Chatter("9", "plain_bot"),
            Chatter("10", "newcomer")
        );

        ChatParticipantsDto list = await ReadAsync();

        list.People.ToDictionary(person => person.Login, person => person.Role)
            .Should()
            .Equal(
                new Dictionary<string, ChatParticipantRole>
                {
                    ["kana"] = ChatParticipantRole.Streamer,
                    ["modbadge"] = ChatParticipantRole.Moderator,
                    ["leadmod"] = ChatParticipantRole.Moderator,
                    ["editor"] = ChatParticipantRole.Viewer,
                    ["modchat"] = ChatParticipantRole.Moderator,
                    ["vipsub"] = ChatParticipantRole.Vip,
                    ["artist"] = ChatParticipantRole.Artist,
                    ["subbed"] = ChatParticipantRole.Subscriber,
                    ["tiered"] = ChatParticipantRole.Subscriber,
                    ["plain_bot"] = ChatParticipantRole.Viewer,
                    ["newcomer"] = ChatParticipantRole.Viewer,
                }
            );
    }

    [Fact]
    public async Task A_bot_account_a_service_bot_and_a_marked_user_are_bots_also_when_they_moderate()
    {
        _db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Custom,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = "20",
                BotUsername = "ourbot",
            }
        );
        Member(Person("20", "ourbot"), ManagementRole.Moderator, MembershipSource.TwitchBadge);
        Person("22", "marked").IsBot = true;
        Answers(Chatter("20", "ourbot"), Chatter("21", "nightbot"), Chatter("22", "marked"));

        ChatParticipantsDto list = await ReadAsync();

        list.People.Select(person => person.Role)
            .Should()
            .Equal(ChatParticipantRole.Bot, ChatParticipantRole.Bot, ChatParticipantRole.Bot);
    }

    [Fact]
    public async Task A_person_carries_their_stored_picture_color_and_pronouns()
    {
        _db.Pronouns.Add(
            new()
            {
                Id = 7,
                Name = "They/Them",
                Subject = "They",
                Object = "Them",
                Possessive = "Their",
                GenderedTerm = "person",
            }
        );
        User miko = Person("30", "miko");
        miko.ProfileImageUrl = "https://example.test/miko.png";
        miko.Color = "#FF0000";
        miko.PronounId = 7;
        Answers(new TwitchChatter("30", "miko", "Miko"));

        ChatParticipantsDto list = await ReadAsync();

        list.People.Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                new ChatParticipantDto(
                    "30",
                    "miko",
                    "Miko",
                    "https://example.test/miko.png",
                    "#FF0000",
                    "They/Them",
                    ChatParticipantRole.Viewer
                )
            );
    }

    [Fact]
    public async Task All_pages_are_read_and_the_total_is_the_one_twitch_gives()
    {
        _api.GetChattersAsync(
                Broadcaster,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string? after = call.Arg<TwitchPageRequest>().After;
                TwitchPage<TwitchChatter> page = after switch
                {
                    null => new([Chatter("1", "one")], "next", 2),
                    _ => new([Chatter("2", "two")], null, 2),
                };
                return Result.Success(page);
            });

        ChatParticipantsDto list = await ReadAsync();

        list.People.Select(person => person.Login).Should().Equal("one", "two");
        list.Total.Should().Be(2);
    }

    [Theory]
    [InlineData(TwitchErrorCodes.MissingScope, ChatParticipantsProblem.MissingScope)]
    [InlineData(TwitchErrorCodes.NoToken, ChatParticipantsProblem.SignIn)]
    [InlineData(TwitchErrorCodes.Unauthorized, ChatParticipantsProblem.SignIn)]
    public async Task A_problem_the_streamer_can_fix_is_named(
        string code,
        ChatParticipantsProblem problem
    )
    {
        Fails(code);

        ChatParticipantsDto list = await ReadAsync();

        list.Problem.Should().Be(problem);
    }

    [Fact]
    public async Task Another_failure_is_a_failure_and_is_not_kept()
    {
        await _db.SaveChangesAsync();
        Fails(TwitchErrorCodes.RateLimited);

        Result<ChatParticipantsDto> failed = await Sut().GetAsync(Broadcaster);
        Answers(Chatter("1", "one"));
        Result<ChatParticipantsDto> next = await Sut().GetAsync(Broadcaster);

        failed.ErrorCode.Should().Be(TwitchErrorCodes.RateLimited);
        next.Value.People.Should().ContainSingle();
    }

    [Fact]
    public async Task One_answer_serves_every_dashboard_for_thirty_seconds()
    {
        Answers(Chatter("1", "one"));
        await ReadAsync();

        _time.Advance(TimeSpan.FromSeconds(29));
        Answers(Chatter("2", "two"));
        ChatParticipantsDto held = await ReadAsync();
        _time.Advance(TimeSpan.FromSeconds(2));
        ChatParticipantsDto fresh = await ReadAsync();

        held.People.Select(person => person.Login).Should().Equal("one");
        fresh.People.Select(person => person.Login).Should().Equal("two");
    }

    [Fact]
    public async Task Dashboards_that_ask_at_the_same_moment_share_one_read()
    {
        await _db.SaveChangesAsync();
        TaskCompletionSource<Result<TwitchPage<TwitchChatter>>> twitch = new();
        _api.GetChattersAsync(
                Broadcaster,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(twitch.Task);

        Task<Result<ChatParticipantsDto>> first = Sut().GetAsync(Broadcaster);
        Task<Result<ChatParticipantsDto>> second = Sut().GetAsync(Broadcaster);
        twitch.SetResult(Result.Success(new TwitchPage<TwitchChatter>([], null, 0)));
        await Task.WhenAll(first, second);

        await _api.Received(1)
            .GetChattersAsync(
                Broadcaster,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_channels_other_platforms_are_named()
    {
        _db.Channels.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                OwnerUserId = _ownerUserId,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "yt",
                Name = "kanayt",
                NameNormalized = "kanayt",
            }
        );
        Answers();

        ChatParticipantsDto list = await ReadAsync();

        list.PlatformsWithoutList.Should().Equal(AuthEnums.Platform.YouTube);
    }
}
