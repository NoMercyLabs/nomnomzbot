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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// What the bot guide reads: the stored choice, whether this channel may have a bot of its own, the real
/// names, and whether the bot that speaks is a moderator.
/// </summary>
public sealed class ChannelBotSetupServiceTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-00000000d181");

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly IBillingTierService _tiers = Substitute.For<IBillingTierService>();
    private readonly IBotModeratorStatusReader _standings =
        Substitute.For<IBotModeratorStatusReader>();
    private readonly IBotModeratorStatusService _status =
        Substitute.For<IBotModeratorStatusService>();
    private readonly IChatSenderPolicy _policy = Substitute.For<IChatSenderPolicy>();
    private readonly IChatProvider _chat = Substitute.For<IChatProvider>();

    public ChannelBotSetupServiceTests()
    {
        PlanAllowsOwnBot(true);
        Reads(BotModeratorStanding.NotObserved);
    }

    [Fact]
    public async Task A_new_channel_has_no_choice_and_nothing_is_granted_before_it_chooses()
    {
        await SeedAsync(choice: null);
        await SeedSharedBotAsync();

        ChannelBotSetupDto setup = await ReadAsync();

        setup.Choice.Should().BeNull();
        setup.OwnBotAllowed.Should().BeTrue();
        setup
            .SharedBot.Should()
            .Be(new BotAccountNameDto("900", "real_shared_bot", "https://pic.test/900.png"));
        await _status.DidNotReceive().ReconcileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("own")]
    public async Task A_stored_choice_is_reported(string choice)
    {
        await SeedAsync(choice);

        (await ReadAsync()).Choice.Should().Be(choice);
    }

    [Fact]
    public async Task A_channel_that_already_has_its_own_bot_counts_as_chosen()
    {
        await SeedAsync(choice: null);
        await SeedOwnBotAsync();

        (await ReadAsync()).Choice.Should().Be("own");
    }

    [Fact]
    public async Task A_plan_without_an_own_bot_says_so()
    {
        await SeedAsync(choice: null);
        PlanAllowsOwnBot(false);

        (await ReadAsync()).OwnBotAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task No_shared_bot_is_named_when_none_is_connected()
    {
        await SeedAsync(choice: null);

        (await ReadAsync()).SharedBot.Should().BeNull();
    }

    [Fact]
    public async Task After_a_choice_an_unknown_role_is_read_from_twitch_once()
    {
        await SeedAsync(choice: "own");
        ChannelTwitchBot bot = new("501", "own_bot");
        _standings
            .ReadAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                new BotModeratorReading(BotModeratorStanding.NotObserved, bot, null),
                new BotModeratorReading(BotModeratorStanding.NotModerator, bot, null)
            );

        ChannelBotSetupDto setup = await ReadAsync();

        setup.IsModerator.Should().BeFalse();
        setup.SpeakingBot.Should().Be(new BotAccountNameDto("501", "own_bot", null));
        await _status.Received(1).ReconcileAsync(Broadcaster, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(BotModeratorStanding.Moderator, true)]
    [InlineData(BotModeratorStanding.NotModerator, false)]
    [InlineData(BotModeratorStanding.NotObserved, null)]
    public async Task The_role_is_told_as_yes_no_or_unknown(
        BotModeratorStanding standing,
        bool? expected
    )
    {
        await SeedAsync(choice: "shared");
        Reads(standing);

        (await ReadAsync()).IsModerator.Should().Be(expected);
    }

    [Fact]
    public async Task Hello_sends_one_line_as_the_channels_own_bot()
    {
        MaySpeak(Result.Success());
        TwitchAccepts(true);

        Result result = await Service().SayHelloAsync(Broadcaster, Broadcaster);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await _chat
            .Received(1)
            .SendMessageAsync(
                Broadcaster,
                "Hi chat! I am the bot of this channel.",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Hello_sends_nothing_for_someone_who_may_not_speak_as_the_bot()
    {
        MaySpeak(Result.Failure("Not yours.", "bot_sender_not_allowed"));

        Result result = await Service().SayHelloAsync(Guid.NewGuid(), Broadcaster);

        result.ErrorCode.Should().Be("FORBIDDEN");
        await _chat
            .DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hello_reports_a_line_that_twitch_did_not_take()
    {
        MaySpeak(Result.Success());
        TwitchAccepts(false);

        Result result = await Service().SayHelloAsync(Broadcaster, Broadcaster);

        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
    }

    private ChannelBotSetupService Service() =>
        new(_db, _tiers, _standings, _status, _policy, _chat);

    private async Task<ChannelBotSetupDto> ReadAsync()
    {
        Result<ChannelBotSetupDto> result = await Service().GetAsync(Broadcaster);
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    private void PlanAllowsOwnBot(bool allowed) =>
        _tiers
            .GetEntitlementAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new EntitlementDto(
                        "tier",
                        allowed,
                        PrioritySupport: false,
                        new Dictionary<string, long>()
                    )
                )
            );

    private void Reads(BotModeratorStanding standing) =>
        _standings
            .ReadAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(new BotModeratorReading(standing, null, null));

    private void MaySpeak(Result answer) =>
        _policy
            .CanSendAsBotAsync(Arg.Any<Guid>(), Broadcaster, Arg.Any<CancellationToken>())
            .Returns(answer);

    private void TwitchAccepts(bool accepted) =>
        _chat
            .SendMessageAsync(Broadcaster, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(accepted);

    private async Task SeedAsync(string? choice)
    {
        _db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.NewGuid(),
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "181",
                ExternalChannelId = "181",
                BotChoice = choice,
            }
        );
        await _db.SaveChangesAsync();
    }

    private async Task SeedSharedBotAsync()
    {
        _db.BotAccounts.Add(
            new()
            {
                Id = Guid.NewGuid(),
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = "900",
                BotUsername = "real_shared_bot",
                IsActive = true,
                ConnectionId = Guid.NewGuid(),
            }
        );
        _db.Users.Add(
            new()
            {
                Id = Guid.NewGuid(),
                TwitchUserId = "900",
                Username = "real_shared_bot",
                UsernameNormalized = "real_shared_bot",
                DisplayName = "real_shared_bot",
                ProfileImageUrl = "https://pic.test/900.png",
            }
        );
        await _db.SaveChangesAsync();
    }

    private async Task SeedOwnBotAsync()
    {
        BotAccount own = new()
        {
            Id = Guid.NewGuid(),
            IdentityType = AuthEnums.BotIdentityType.Custom,
            Platform = AuthEnums.Platform.Twitch,
            BotUserId = "501",
            BotUsername = "own_bot",
            IsActive = true,
        };
        _db.BotAccounts.Add(own);
        _db.ChannelBotAuthorizations.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                BotAccountId = own.Id,
                AuthorizedAt = DateTime.UtcNow,
                IsActive = true,
            }
        );
        await _db.SaveChangesAsync();
    }
}
