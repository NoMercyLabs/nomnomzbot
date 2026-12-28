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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.PipelineActions;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Messaging;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A whisper can be private. In a Kick run it only reaches the Twitch account the named person connected; a
/// number or a name from Kick is never looked up on Twitch.
/// </summary>
public sealed class SendWhisperOtherPlatformTests : IAsyncLifetime
{
    private const string Secret = "the secret";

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
    [InlineData("{user.id}")]
    [InlineData("{user.name}")]
    [InlineData("@{user.name}")]
    [InlineData("Kick Person")]
    [InlineData("kick_person")]
    public async Task The_chatter_with_a_connected_account_gets_the_whisper_there(string recipient)
    {
        await _people.SeedChatterAsync(linked: true);

        ActionResult result = await WhisperAsync(SharedPlatformIdFixture.KickRun(), recipient);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyWhisperWentToAsync(KickCast.ChatterTwitchId);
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
    public async Task The_chatter_without_a_connected_account_gets_nothing(
        string recipient,
        bool isKnown
    )
    {
        if (isKnown)
            await _people.SeedChatterAsync(linked: false);
        PipelineExecutionContext run = SharedPlatformIdFixture.KickRun();

        ActionResult result = await WhisperAsync(run, recipient);

        AssertRefused(result, run);
    }

    [Fact]
    public async Task A_typed_name_with_a_connected_account_reaches_that_account()
    {
        ActionResult result = await WhisperAsync(
            KickCast.RunWithArgs($"@{KickCast.FriendLogin} hi"),
            "{args.1}"
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyWhisperWentToAsync(KickCast.FriendTwitchId);
    }

    [Theory]
    [InlineData(KickCast.StrangerLogin)]
    [InlineData(KickCast.UnknownName)]
    [InlineData(KickCast.TwinName)]
    public async Task A_typed_name_without_one_sure_account_gets_nothing(string name)
    {
        PipelineExecutionContext run = KickCast.RunWithArgs($"{name} hi");

        ActionResult result = await WhisperAsync(run, "{args.1}");

        AssertRefused(result, run);
    }

    [Fact]
    public async Task A_person_the_lookup_step_found_only_on_twitch_gets_nothing()
    {
        PipelineExecutionContext run = SharedPlatformIdFixture.KickRun();
        await new LookupUserAction(_people.Db).ExecuteAsync(
            run,
            new()
            {
                Type = "lookup_user",
                Parameters = new()
                {
                    ["user"] = JsonSerializer.SerializeToElement(
                        SharedPlatformIdFixture.TwitchLogin
                    ),
                },
            }
        );
        run.Variables["user.found"].Should().Be("true");

        ActionResult result = await WhisperAsync(run, "{user.login}");

        AssertRefused(result, run);
    }

    [Fact]
    public async Task A_name_the_streamer_wrote_is_a_twitch_name()
    {
        ActionResult result = await WhisperAsync(
            SharedPlatformIdFixture.KickRun(),
            KickCast.FriendLogin
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyWhisperWentToAsync(EveryNameTwitchDirectory.IdFoundByName);
    }

    [Theory]
    [InlineData("{user.id}", SharedPlatformIdFixture.SharedId)]
    [InlineData("{args.1}", EveryNameTwitchDirectory.IdFoundByName)]
    public async Task A_twitch_run_whispers_as_before(string recipient, string reached)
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
        run.Variables["user.name"] = SharedPlatformIdFixture.TwitchLogin;
        run.Variables["args.1"] = KickCast.FriendLogin;

        ActionResult result = await WhisperAsync(run, recipient);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await AssertOnlyWhisperWentToAsync(reached);
    }

    private async Task<ActionResult> WhisperAsync(PipelineExecutionContext run, string recipient)
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        SendWhisperAction action = new(
            TestTemplateResolver.Create(),
            _users,
            new MentionTargetResolver(_people.Db),
            [new TwitchWhisperDirectMessageSender(_whispers)],
            new WhisperRecipientCap(TimeProvider.System),
            chat,
            _people.Db
        );
        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = "send_whisper",
                Parameters = new()
                {
                    ["recipient"] = JsonSerializer.SerializeToElement(recipient),
                    ["message"] = JsonSerializer.SerializeToElement(Secret),
                },
            }
        );
    }

    private async Task AssertOnlyWhisperWentToAsync(string twitchId)
    {
        _whispers.ReceivedCalls().Should().ContainSingle();
        await _whispers
            .Received(1)
            .SendWhisperAsync(
                SharedPlatformIdFixture.Channel,
                twitchId,
                Secret,
                Arg.Any<CancellationToken>()
            );
    }

    private void AssertRefused(ActionResult result, PipelineExecutionContext run)
    {
        result.Succeeded.Should().BeFalse();
        run.FailureReply.Should()
            .Be("A whisper needs a Twitch account, and I don't know one for this person.");
        _whispers.ReceivedCalls().Should().BeEmpty();
        _users.ReceivedCalls().Should().BeEmpty();
    }
}
