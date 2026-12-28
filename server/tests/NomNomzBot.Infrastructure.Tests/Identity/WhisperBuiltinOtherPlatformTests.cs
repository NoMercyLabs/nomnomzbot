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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Platform.Messaging;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// <c>!whisper</c> typed in Kick or YouTube chat only reaches the Twitch account the named person connected,
/// and says so in chat when there is none.
/// </summary>
public sealed class WhisperBuiltinOtherPlatformTests : IAsyncLifetime
{
    private const string NoAccount =
        "A whisper needs a Twitch account, and I don't know one for this person.";

    private readonly ITwitchWhispersApi _whispers = Substitute.For<ITwitchWhispersApi>();
    private readonly ITwitchUsersApi _users = EveryNameTwitchDirectory.Create();
    private SharedPlatformIdFixture _people = null!;

    public async Task InitializeAsync()
    {
        _people = await SharedPlatformIdFixture.CreateAsync();
        await _people.SeedOthersAsync();
        _whispers
            .SendWhisperAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
    }

    public Task DisposeAsync()
    {
        _people.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(KickCast.FriendLogin)]
    [InlineData("@Kick_Friend")]
    public async Task A_person_with_a_connected_account_gets_it_there(string typed)
    {
        string reply = await WhisperAsync(AuthEnums.Platform.Kick, $"{typed} the secret");

        reply.Should().Be("Whispered found_by_id.");
        await AssertOnlyWhisperWentToAsync(KickCast.FriendTwitchId);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, KickCast.StrangerLogin)]
    [InlineData(AuthEnums.Platform.Kick, KickCast.UnknownName)]
    [InlineData(AuthEnums.Platform.Kick, KickCast.TwinName)]
    [InlineData(AuthEnums.Platform.Kick, SharedPlatformIdFixture.TwitchLogin)]
    [InlineData(AuthEnums.Platform.YouTube, KickCast.FriendLogin)]
    public async Task A_name_without_one_sure_account_gets_nothing(string platform, string typed)
    {
        string reply = await WhisperAsync(platform, $"{typed} the secret");

        reply.Should().Be(NoAccount);
        _whispers.ReceivedCalls().Should().BeEmpty();
        _users.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task In_twitch_chat_the_name_is_a_twitch_name()
    {
        string reply = await WhisperAsync(AuthEnums.Platform.Twitch, "@Kick_Friend the secret");

        reply.Should().Be($"Whispered {KickCast.FriendLogin}.");
        await AssertOnlyWhisperWentToAsync(EveryNameTwitchDirectory.IdFoundByName);
    }

    private async Task<string> WhisperAsync(string platform, string args)
    {
        WhisperBuiltin builtin = new(
            _users,
            [new TwitchWhisperDirectMessageSender(_whispers)],
            TestBuiltinComposer.Create(),
            new MentionTargetResolver(_people.Db),
            new WhisperRecipientCap(TimeProvider.System),
            _people.Db
        );
        BuiltinCommandContext context = new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            TriggeringUserId = SharedPlatformIdFixture.SharedId,
            TriggeringPlatform = platform,
            TriggeringUserLogin = SharedPlatformIdFixture.KickLogin,
            TriggeringUserDisplayName = "Kick Person",
            Args = args,
        };
        Result<string> reply = await builtin.ExecuteAsync(context);
        reply.IsSuccess.Should().BeTrue(reply.ErrorMessage);
        return reply.Value;
    }

    private async Task AssertOnlyWhisperWentToAsync(string twitchId)
    {
        _whispers.ReceivedCalls().Should().ContainSingle();
        await _whispers
            .Received(1)
            .SendWhisperAsync(
                SharedPlatformIdFixture.Channel,
                twitchId,
                "the secret",
                Arg.Any<CancellationToken>()
            );
    }
}
