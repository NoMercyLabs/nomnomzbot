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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using Channel = NomNomzBot.Domain.Identity.Entities.Channel;
using User = NomNomzBot.Domain.Identity.Entities.User;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>
/// The shoutout texts belong to the streamer, and a person from another platform is never mistaken for the
/// Twitch account that has the same number or the same name.
/// </summary>
public sealed class LinkedChannelShoutoutTests : IDisposable
{
    private const string KickId = "777";
    private const string KickName = "same_name";
    private const string LinkedTwitchId = "1001";

    private readonly LinkedChannelsDatabase _database = new();
    private readonly ITwitchChatApi _chat = Substitute.For<ITwitchChatApi>();
    private readonly ITwitchUsersApi _users = Substitute.For<ITwitchUsersApi>();

    public LinkedChannelShoutoutTests()
    {
        _chat
            .SendShoutoutAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _chat
            .SendAnnouncementAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        // Twitch knows an account for every id and every name, as the real one mostly does.
        _users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Found(call.Arg<IReadOnlyList<string>>()[0], "found_by_id"));
        _users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Found("9999", call.Arg<IReadOnlyList<string>>()[0]));
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_linked_chat_uses_the_texts_of_the_main_channel_and_a_stranger_keeps_their_own()
    {
        await using (AppDbContext seed = _database.NewContext())
        {
            await SetDefaultTextAsync(seed, LinkedChannelsDatabase.Twitch, "main default");
            await SetDefaultTextAsync(seed, LinkedChannelsDatabase.YouTube, "old linked default");
            await SetDefaultTextAsync(seed, LinkedChannelsDatabase.UnlinkedYouTube, "stranger");
            seed.ShoutoutOverrides.Add(
                new()
                {
                    BroadcasterId = LinkedChannelsDatabase.Twitch,
                    TargetTwitchUserId = LinkedTwitchId,
                    TargetDisplayName = "Friend",
                    MessageTemplate = "main line for a friend",
                }
            );
            await seed.SaveChangesAsync();
        }

        (await TextAsync(LinkedChannelsDatabase.YouTube, LinkedTwitchId))
            .Should()
            .Be("main line for a friend");
        (await TextAsync(LinkedChannelsDatabase.YouTube, "2002")).Should().Be("main default");
        (await TextAsync(LinkedChannelsDatabase.UnlinkedYouTube, LinkedTwitchId))
            .Should()
            .Be("stranger");
    }

    [Theory]
    [InlineData("{user.id}")]
    [InlineData("{user.name}")]
    [InlineData("{target.id}")]
    [InlineData(KickId)]
    public async Task A_Kick_viewer_without_a_known_Twitch_account_is_refused_and_nobody_is_shouted_out(
        string target
    )
    {
        await SaveKickViewerAsync(twitchUserId: null);

        (ActionResult result, PipelineExecutionContext run) = await ShoutOutAsync(target);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be(ShoutoutAction.NoTwitchAccountText);
        run.FailureReply.Should().Be(ShoutoutAction.NoTwitchAccountText);
        _users.ReceivedCalls().Should().BeEmpty();
        _chat.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("{user.id}")]
    [InlineData("{user.name}")]
    public async Task A_Kick_viewer_with_a_linked_Twitch_account_is_shouted_out_on_that_account(
        string target
    )
    {
        await SaveKickViewerAsync(LinkedTwitchId);

        (ActionResult result, _) = await ShoutOutAsync(target);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _chat
            .Received(1)
            .SendShoutoutAsync(
                LinkedChannelsDatabase.Twitch,
                LinkedTwitchId,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_channel_that_a_Kick_viewer_types_is_still_found_on_Twitch()
    {
        await SaveKickViewerAsync(twitchUserId: null);

        (ActionResult result, _) = await ShoutOutAsync("@some_streamer");

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _chat
            .Received(1)
            .SendShoutoutAsync(LinkedChannelsDatabase.Twitch, "9999", Arg.Any<CancellationToken>());
    }

    private async Task<string?> TextAsync(Guid channelId, string targetId)
    {
        await using AppDbContext db = _database.NewRequestContext(channelId);
        ShoutoutTemplateSelection selection = await ShoutoutTestFactory
            .Sender(
                _chat,
                Substitute.For<IChannelRegistry>(),
                db,
                Substitute.For<ITtsDispatchService>(),
                TimeProvider.System
            )
            .SelectTemplateAsync(
                channelId,
                Account(targetId, "friend"),
                string.Empty,
                CancellationToken.None
            );
        return selection.Template;
    }

    private async Task<(ActionResult Result, PipelineExecutionContext Run)> ShoutOutAsync(
        string target
    )
    {
        await using AppDbContext db = _database.NewContext();
        ShoutoutAction action = ShoutoutTestFactory.Create(
            _chat,
            _users,
            Substitute.For<IChannelRegistry>(),
            db,
            TestTemplateResolver.Create(),
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );
        PipelineExecutionContext run = new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            TriggeredByUserId = KickId,
            TriggeredByDisplayName = KickName,
            TriggeredByPlatform = AuthEnums.Platform.Kick,
            MessageId = "m1",
            RawMessage = "!so",
        };
        run.Variables["user.id"] = KickId;
        run.Variables["user.name"] = KickName;
        run.Variables["target.id"] = KickId;
        run.Variables["target.name"] = KickName;
        ActionDefinition step = new()
        {
            Type = "shoutout",
            Parameters = new() { ["user_id"] = JsonSerializer.SerializeToElement(target) },
        };
        return (await action.ExecuteAsync(run, step), run);
    }

    private async Task SaveKickViewerAsync(string? twitchUserId)
    {
        await using AppDbContext db = _database.NewContext();
        User viewer = new()
        {
            TwitchUserId = twitchUserId,
            Username = KickName,
            UsernameNormalized = KickName,
            DisplayName = KickName,
        };
        db.Users.Add(viewer);
        db.UserIdentities.Add(
            new()
            {
                UserId = viewer.Id,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = KickId,
                ProviderUsername = KickName,
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task SetDefaultTextAsync(AppDbContext db, Guid channelId, string text)
    {
        Channel channel = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Id == channelId);
        channel.ShoutoutTemplate = text;
    }

    private static Result<IReadOnlyList<TwitchUser>> Found(string id, string login) =>
        Result.Success<IReadOnlyList<TwitchUser>>([Account(id, login)]);

    private static TwitchUser Account(string id, string login) =>
        new(
            Id: id,
            Login: login,
            DisplayName: login,
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );
}
