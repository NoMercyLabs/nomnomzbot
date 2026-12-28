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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A raid cannot be taken back. In a Kick run a Kick person is only raided on the Twitch account they
/// connected; a name the bot knows nobody by is still read as a Twitch channel.
/// </summary>
public sealed class StartRaidOtherPlatformTests : IAsyncLifetime
{
    private readonly ITwitchRaidsApi _raids = Substitute.For<ITwitchRaidsApi>();
    private readonly ITwitchUsersApi _users = EveryNameTwitchDirectory.Create();
    private readonly ITwitchStreamsApi _streams = Substitute.For<ITwitchStreamsApi>();
    private SharedPlatformIdFixture _people = null!;

    public async Task InitializeAsync()
    {
        _people = await SharedPlatformIdFixture.CreateAsync();
        await _people.SeedOthersAsync();
        _raids
            .StartRaidAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TwitchRaid(DateTimeOffset.UnixEpoch, false)));
        // Every channel is live, so only the account decides who is raided.
        _streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchPage<TwitchStream>(
                        [LiveStream(call.Arg<TwitchStreamsFilter>().UserIds![0])],
                        null,
                        1
                    )
                )
            );
    }

    public Task DisposeAsync()
    {
        _people.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData("{user.id}")]
    [InlineData("{user.name}")]
    [InlineData("@{user.name}")]
    [InlineData("Kick Person")]
    [InlineData("kick_person")]
    public async Task The_chatter_with_a_connected_account_is_raided_there(string target)
    {
        await _people.SeedChatterAsync(linked: true);

        ActionResult result = await RaidAsync(SharedPlatformIdFixture.KickRun(), target);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyRaidWentToAsync(KickCast.ChatterTwitchId);
    }

    [Theory]
    [InlineData("{user.id}", true)]
    [InlineData("{user.name}", true)]
    [InlineData("@{user.name}", true)]
    [InlineData("Kick Person", true)]
    [InlineData("{user.id}", false)]
    [InlineData("{user.name}", false)]
    [InlineData("@{user.name}", false)]
    [InlineData("Kick Person", false)]
    public async Task The_chatter_without_a_connected_account_is_not_raided(
        string target,
        bool isKnown
    )
    {
        if (isKnown)
            await _people.SeedChatterAsync(linked: false);
        PipelineExecutionContext run = SharedPlatformIdFixture.KickRun();

        ActionResult result = await RaidAsync(run, target);

        AssertRefused(result, run);
    }

    [Fact]
    public async Task A_typed_name_with_a_connected_account_is_raided_there()
    {
        ActionResult result = await RaidAsync(
            KickCast.RunWithArgs($"@{KickCast.FriendLogin}"),
            "{args.1}"
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyRaidWentToAsync(KickCast.FriendTwitchId);
    }

    [Theory]
    [InlineData(KickCast.StrangerLogin)]
    [InlineData(KickCast.TwinName)]
    public async Task A_kick_name_without_one_sure_account_is_not_raided(string name)
    {
        PipelineExecutionContext run = KickCast.RunWithArgs(name);

        ActionResult result = await RaidAsync(run, "{args.1}");

        AssertRefused(result, run);
    }

    [Theory]
    [InlineData("{args.1}", KickCast.UnknownName)]
    [InlineData(KickCast.FriendLogin, "")]
    public async Task A_name_nobody_on_kick_has_or_the_streamer_wrote_is_a_twitch_channel(
        string target,
        string args
    )
    {
        ActionResult result = await RaidAsync(KickCast.RunWithArgs(args), target);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyRaidWentToAsync(EveryNameTwitchDirectory.IdFoundByName);
    }

    [Theory]
    [InlineData("{user.id}", SharedPlatformIdFixture.SharedId)]
    [InlineData("{args.1}", EveryNameTwitchDirectory.IdFoundByName)]
    public async Task A_twitch_run_raids_as_before(string target, string reached)
    {
        PipelineExecutionContext run = new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            TriggeredByUserId = SharedPlatformIdFixture.SharedId,
            TriggeredByPlatform = AuthEnums.Platform.Twitch,
            TriggeredByDisplayName = "Twitch Person",
            MessageId = "message-1",
            RawMessage = "!run",
        };
        run.Variables["user.id"] = SharedPlatformIdFixture.SharedId;
        run.Variables["args.1"] = KickCast.FriendLogin;

        ActionResult result = await RaidAsync(run, target);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyRaidWentToAsync(reached);
    }

    private async Task<ActionResult> RaidAsync(PipelineExecutionContext run, string target)
    {
        StartRaidAction action = new(
            _raids,
            _users,
            _streams,
            Substitute.For<IEventBus>(),
            NullLogger<StartRaidAction>.Instance,
            new MentionTargetResolver(_people.Db),
            new OutgoingRaidStreamGate(
                TimeProvider.System,
                NullLogger<OutgoingRaidStreamGate>.Instance
            ),
            _people.Db
        );
        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = "start_raid",
                Parameters = new() { ["target"] = JsonSerializer.SerializeToElement(target) },
            }
        );
    }

    private async Task AssertOnlyRaidWentToAsync(string twitchId)
    {
        _raids.ReceivedCalls().Should().ContainSingle();
        await _raids
            .Received(1)
            .StartRaidAsync(
                SharedPlatformIdFixture.Channel,
                twitchId,
                Arg.Any<CancellationToken>()
            );
    }

    private void AssertRefused(ActionResult result, PipelineExecutionContext run)
    {
        result.Succeeded.Should().BeFalse();
        run.FailureReply.Should()
            .Be("A raid needs a Twitch account, and I don't know one for this person.");
        _raids.ReceivedCalls().Should().BeEmpty();
        _users.ReceivedCalls().Should().BeEmpty();
        _streams.ReceivedCalls().Should().BeEmpty();
    }

    private static TwitchStream LiveStream(string userId) =>
        new(
            Id: "s1",
            UserId: userId,
            UserLogin: userId,
            UserName: userId,
            GameId: "1",
            GameName: "Game",
            Type: "live",
            Title: "title",
            Tags: [],
            ViewerCount: 1,
            StartedAt: DateTimeOffset.UnixEpoch,
            Language: "en",
            ThumbnailUrl: "",
            IsMature: false
        );
}
