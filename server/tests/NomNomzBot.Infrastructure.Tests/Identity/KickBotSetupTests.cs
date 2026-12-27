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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Integrations.Kick;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The bot guide on a Kick channel: it reads and changes the Kick accounts, and never asks Twitch anything.
/// </summary>
public sealed class KickBotSetupTests
{
    private const string StreamerAccount = "12345";
    private const string BotAccount = "777";
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-00000000d1a2");

    private readonly KickTokenProviderFixture _fixture = new();
    private readonly IBillingTierService _tiers = Substitute.For<IBillingTierService>();
    private readonly IBotModeratorStatusReader _standings =
        Substitute.For<IBotModeratorStatusReader>();
    private readonly IBotModeratorStatusService _status =
        Substitute.For<IBotModeratorStatusService>();
    private readonly IChatSenderPolicy _policy = Substitute.For<IChatSenderPolicy>();
    private readonly IChatProvider _chat = Substitute.For<IChatProvider>();
    private readonly IAuthService _auth = Substitute.For<IAuthService>();
    private readonly ITwitchEventSubService _eventSub = Substitute.For<ITwitchEventSubService>();
    private readonly IIntegrationOAuthService _connections =
        Substitute.For<IIntegrationOAuthService>();
    private readonly IBotIdentityCacheInvalidation _botIdentities =
        Substitute.For<IBotIdentityCacheInvalidation>();

    public KickBotSetupTests()
    {
        _standings
            .ReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new BotModeratorReading(BotModeratorStanding.NotObserved, null, null));
        _tiers
            .GetEntitlementAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Plan(ownBot: false));
        _connections
            .DisconnectAsync(
                Arg.Any<Guid>(),
                AuthEnums.IntegrationProvider.KickBot,
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success())
            .AndDoes(call => Revoke(call.ArgAt<Guid>(0)));
    }

    [Fact]
    public async Task The_streamers_kick_account_is_named_and_twitch_is_not_asked()
    {
        Guid kick = await AddKickAsync(AuthEnums.BotChoice.Shared);
        _fixture.Db.UserIdentities.Add(
            new()
            {
                UserId = Owner,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = StreamerAccount,
                ProviderUsername = "streamer",
                ProviderAvatarUrl = "https://pic.test/kick.png",
            }
        );
        await _fixture.Db.SaveChangesAsync();

        ChannelBotSetupDto setup = await ReadAsync(kick);

        setup.Choice.Should().Be("shared");
        setup
            .OwnAccount.Should()
            .Be(
                new BotAccountNameDto(StreamerAccount, StreamerAccount, "https://pic.test/kick.png")
            );
        setup.OwnAccountCanChat.Should().BeTrue();
        setup.SharedBot.Should().BeNull("Kick does not tell the name of the shared bot");
        setup.SpeakingBot.Should().BeNull();
        setup.IsModerator.Should().BeNull();
        await NothingWentToTwitchAsync();
    }

    [Fact]
    public async Task A_connected_kick_bot_is_the_choice_and_the_speaking_bot()
    {
        Guid kick = await AddKickAsync(AuthEnums.BotChoice.Shared);
        await _fixture.ConnectOwnBotAsync(kick, BotAccount, "bot-token");

        ChannelBotSetupDto setup = await ReadAsync(kick);

        setup.Choice.Should().Be("own");
        setup.SpeakingBot.Should().Be(new BotAccountNameDto(BotAccount, BotAccount, null));
    }

    [Fact]
    public async Task A_sign_in_without_the_chat_scope_may_not_write()
    {
        Guid kick = await AddKickAsync(choice: null);
        await TakeChatScopeAwayAsync();

        ChannelBotSetupDto setup = await ReadAsync(kick);

        setup.OwnAccount.Should().NotBeNull();
        setup.OwnAccountCanChat.Should().BeFalse();
    }

    [Fact]
    public async Task The_plan_of_the_main_channel_decides_about_an_own_bot()
    {
        Guid main = await _fixture.AddChannelAsync(AuthEnums.Platform.Twitch, "181", Owner);
        Guid kick = await AddKickAsync(choice: null);
        _tiers.GetEntitlementAsync(main, Arg.Any<CancellationToken>()).Returns(Plan(ownBot: true));

        (await ReadAsync(kick)).OwnBotAllowed.Should().BeTrue();
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("streamer")]
    public async Task A_choice_is_stored_on_the_kick_channel_without_a_word_to_twitch(string choice)
    {
        Guid main = await _fixture.AddChannelAsync(AuthEnums.Platform.Twitch, "181", Owner);
        Guid kick = await AddKickAsync(choice: null);

        Result picked = await Service().ChooseAsync(kick, choice);

        picked.IsSuccess.Should().BeTrue(picked.ErrorMessage);
        (await StoredChoiceAsync(kick)).Should().Be(choice);
        (await StoredChoiceAsync(main)).Should().BeNull();
        _botIdentities.Received(1).InvalidateTenant(kick);
        await NothingWentToTwitchAsync();
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("streamer")]
    public async Task A_choice_that_could_not_write_is_refused_and_the_own_bot_stays(string choice)
    {
        Guid kick = await AddKickAsync(choice: null);
        await TakeChatScopeAwayAsync();
        await _fixture.ConnectOwnBotAsync(kick, BotAccount, "bot-token");

        Result refused = await Service().ChooseAsync(kick, choice);

        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
        refused
            .ErrorMessage.Should()
            .Be("Your Kick sign-in may not write in chat yet. Connect Kick again first.");
        (await StoredChoiceAsync(kick)).Should().BeNull();
        (await ReadAsync(kick)).Choice.Should().Be("own");
    }

    [Fact]
    public async Task Own_is_never_picked_by_hand()
    {
        Guid kick = await AddKickAsync(choice: null);

        Result refused = await Service().ChooseAsync(kick, "own");

        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
        refused.ErrorMessage.Should().Contain("signing it in");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_choice_signs_the_kick_bot_out_first(bool connectedOnMainChannel)
    {
        Guid main = await _fixture.AddChannelAsync(AuthEnums.Platform.Twitch, "181", Owner);
        Guid kick = await AddKickAsync(choice: null);
        Guid connectedOn = connectedOnMainChannel switch
        {
            true => main,
            false => kick,
        };
        await _fixture.ConnectOwnBotAsync(connectedOn, BotAccount, "bot-token");

        Result picked = await Service().ChooseAsync(kick, "shared");

        picked.IsSuccess.Should().BeTrue(picked.ErrorMessage);
        ChannelBotSetupDto setup = await ReadAsync(kick);
        setup.Choice.Should().Be("shared");
        setup.SpeakingBot.Should().BeNull();
    }

    [Fact]
    public async Task A_kick_bot_that_cannot_be_signed_out_keeps_the_old_choice()
    {
        Guid kick = await AddKickAsync(choice: null);
        await _fixture.ConnectOwnBotAsync(kick, BotAccount, "bot-token");
        _connections
            .DisconnectAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("Vault is down.", "SERVICE_UNAVAILABLE"));

        Result picked = await Service().ChooseAsync(kick, "shared");

        picked.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        (await StoredChoiceAsync(kick)).Should().BeNull();
    }

    [Fact]
    public async Task Hello_that_kick_did_not_take_names_kick()
    {
        Guid kick = await AddKickAsync(choice: null);
        _policy
            .CanSendAsBotAsync(Owner, kick, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _chat
            .SendMessageAsync(kick, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        Result result = await Service().SayHelloAsync(Owner, kick);

        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        result.ErrorMessage.Should().Be("Kick did not accept the line. Sign the bot in again.");
    }

    private ChannelBotSetupService Service() =>
        new(
            _fixture.Db,
            _tiers,
            _standings,
            _status,
            _policy,
            _chat,
            _auth,
            _botIdentities,
            new(_eventSub, NullLogger<ChannelChatReader>.Instance),
            new(_fixture.Db, _connections, _botIdentities)
        );

    private async Task<ChannelBotSetupDto> ReadAsync(Guid channelId)
    {
        Result<ChannelBotSetupDto> result = await Service().GetAsync(channelId);
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    private Task<string?> StoredChoiceAsync(Guid channelId) =>
        _fixture
            .Db.Channels.AsNoTracking()
            .Where(channel => channel.Id == channelId)
            .Select(channel => channel.BotChoice)
            .SingleAsync();

    private async Task NothingWentToTwitchAsync()
    {
        await _status.DidNotReceive().ReconcileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _eventSub.ReceivedCalls().Should().BeEmpty();
        _auth.ReceivedCalls().Should().BeEmpty();
    }

    private async Task<Guid> AddKickAsync(string? choice)
    {
        Guid id = await _fixture.AddChannelAsync(AuthEnums.Platform.Kick, StreamerAccount, Owner);
        Channel channel = await _fixture.Db.Channels.SingleAsync(row => row.Id == id);
        channel.BotChoice = choice;
        await _fixture.Db.SaveChangesAsync();
        await _fixture.ConnectStreamerAsync(id, StreamerAccount, "streamer-token");
        return id;
    }

    private async Task TakeChatScopeAwayAsync()
    {
        IntegrationConnection signIn = await _fixture.Db.IntegrationConnections.SingleAsync(row =>
            row.Provider == AuthEnums.IntegrationProvider.Kick
        );
        signIn.Scopes = ["user:read"];
        await _fixture.Db.SaveChangesAsync();
    }

    private void Revoke(Guid channelId)
    {
        foreach (
            IntegrationConnection row in _fixture.Db.IntegrationConnections.Where(row =>
                row.BroadcasterId == channelId
                && row.Provider == AuthEnums.IntegrationProvider.KickBot
            )
        )
            row.Status = AuthEnums.IntegrationStatus.Revoked;
        _fixture.Db.SaveChanges();
    }

    private static Result<EntitlementDto> Plan(bool ownBot) =>
        Result.Success(
            new EntitlementDto(
                "tier",
                ownBot,
                PrioritySupport: false,
                new Dictionary<string, long>()
            )
        );
}
