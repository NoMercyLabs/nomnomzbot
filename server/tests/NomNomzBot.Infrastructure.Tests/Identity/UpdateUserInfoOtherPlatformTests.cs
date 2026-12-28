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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;
using User = NomNomzBot.Domain.Identity.Entities.User;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// <c>!update</c> in Kick chat only reads the profile of the Twitch account the person connected. Without one
/// it keeps the Kick names, and the row of the Twitch person with the same number stays as it was.
/// </summary>
public sealed class UpdateUserInfoOtherPlatformTests : IAsyncLifetime
{
    private const int Moderator = 10;
    private const string OwnUnknown =
        "@kick_person I can only read your name here. For the rest of your profile I need your Twitch account, and I don't know it.";

    private readonly ITwitchUsersApi _users = EveryNameTwitchDirectory.Create();
    private SharedPlatformIdFixture _people = null!;

    public async Task InitializeAsync()
    {
        _people = await SharedPlatformIdFixture.CreateAsync();
        await _people.SeedOthersAsync();
    }

    public Task DisposeAsync()
    {
        _people.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task The_chatter_with_a_connected_account_gets_that_profile_on_their_own_row()
    {
        Guid chatter = await _people.SeedChatterAsync(linked: true);

        string reply = await UpdateAsync(string.Empty, level: 0);

        reply.Should().Be("Updated user info for found_by_id!");
        await AssertOnlyAccountAskedAsync(KickCast.ChatterTwitchId);
        User row = await RowAsync(KickCast.ChatterTwitchId);
        row.Id.Should().Be(chatter);
        row.Username.Should().Be(EveryNameTwitchDirectory.LoginFoundById);
        await _people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task The_chatter_without_a_connected_account_is_told_so()
    {
        string reply = await UpdateAsync(string.Empty, level: 0);

        reply.Should().Be(OwnUnknown);
        _users.ReceivedCalls().Should().BeEmpty();
        // The names the chat message carried are still saved, on a Kick person of their own.
        (await _people.KickPersonAsync())
            .Should()
            .NotBe(_people.TwitchPerson);
        await _people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task A_moderator_updates_the_connected_account_of_the_named_person()
    {
        string reply = await UpdateAsync($"@{KickCast.FriendLogin}", Moderator);

        reply.Should().Be("Updated user info for found_by_id!");
        await AssertOnlyAccountAskedAsync(KickCast.FriendTwitchId);
        (await RowAsync(KickCast.FriendTwitchId))
            .Username.Should()
            .Be(EveryNameTwitchDirectory.LoginFoundById);
        await _people.AssertTwitchPersonUnchangedAsync();
    }

    [Theory]
    [InlineData(KickCast.StrangerLogin)]
    [InlineData(KickCast.UnknownName)]
    [InlineData(SharedPlatformIdFixture.TwitchLogin)]
    public async Task A_moderator_who_names_a_person_without_an_account_is_told_so(string name)
    {
        string reply = await UpdateAsync(name, Moderator);

        reply
            .Should()
            .Be(
                $"I can only read profiles from Twitch, and I don't know a Twitch account for {name}."
            );
        _users.ReceivedCalls().Should().BeEmpty();
        await _people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task The_text_the_channel_wrote_is_what_chat_reads()
    {
        FakeChannelBuiltinReplies channelText = new FakeChannelBuiltinReplies().Set(
            SharedPlatformIdFixture.Channel,
            BuiltinResponseSlots.UpdateUserInfo.Key,
            BuiltinResponseSlots.UpdateUserInfo.OwnTwitchUnknown,
            "Connect Twitch first, {user}."
        );

        string reply = await UpdateAsync(string.Empty, level: 0, channelText);

        // Chat addresses a shown name that is not the login by the login.
        reply.Should().Be("Connect Twitch first, kick_person.");
        _users.ReceivedCalls().Should().BeEmpty();
        await _people.AssertTwitchPersonUnchangedAsync();
    }

    private async Task<string> UpdateAsync(
        string args,
        int level,
        FakeChannelBuiltinReplies? channelText = null
    )
    {
        UpdateUserInfoBuiltin builtin = new(
            _users,
            _people.Users,
            _people.Db,
            TestBuiltinComposer.Create(channelText),
            new MentionTargetResolver(_people.Db)
        );
        BuiltinCommandContext context = new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            TriggeringUserId = SharedPlatformIdFixture.SharedId,
            TriggeringPlatform = AuthEnums.Platform.Kick,
            TriggeringUserLogin = SharedPlatformIdFixture.KickLogin,
            TriggeringUserDisplayName = "Kick Person",
            RoleLevel = level,
            Args = args,
        };
        Result<string> reply = await builtin.ExecuteAsync(context);
        reply.IsSuccess.Should().BeTrue(reply.ErrorMessage);
        return reply.Value;
    }

    private async Task AssertOnlyAccountAskedAsync(string twitchId)
    {
        _users.ReceivedCalls().Should().ContainSingle();
        await _users
            .Received(1)
            .GetUsersByIdsAsync(
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == twitchId),
                Arg.Any<CancellationToken>()
            );
    }

    private Task<User> RowAsync(string twitchId) =>
        _people.Db.Users.AsNoTracking().SingleAsync(row => row.TwitchUserId == twitchId);
}
