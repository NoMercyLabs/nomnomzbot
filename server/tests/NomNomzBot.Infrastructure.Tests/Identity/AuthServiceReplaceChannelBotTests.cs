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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// "Change account" replaces a channel's own bot: one channel has at most one bot of its own, and one
/// disconnect gives the channel back to the shared bot.
/// </summary>
public sealed class AuthServiceReplaceChannelBotTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c181");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000c182");
    private static readonly Guid ChannelConnection = Guid.Parse(
        "0192a000-0000-7000-8000-00000000c183"
    );

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly IIntegrationTokenVault _vault = Substitute.For<IIntegrationTokenVault>();
    private readonly RecordingEventBus _bus = new();

    public AuthServiceReplaceChannelBotTests()
    {
        _vault
            .UpsertConnectionAsync(Arg.Any<UpsertConnectionDto>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new IntegrationConnectionDto(
                        ChannelConnection,
                        Channel,
                        "twitch_bot",
                        null,
                        null,
                        "connected",
                        [],
                        false,
                        null,
                        null,
                        0
                    )
                )
            );
        _vault
            .StoreTokensAsync(
                Arg.Any<Guid>(),
                Arg.Any<StoreTokensDto>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _vault
            .RevokeConnectionAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _vault
            .GetAccessTokenAsync(ChannelConnection, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new DecryptedTokenDto("token", "Bearer", null, false)));
    }

    [Fact]
    public async Task Connecting_a_second_own_bot_leaves_only_that_one_in_the_channel()
    {
        AuthService service = Service();

        await ConnectAsync(service, "501", "first_bot");
        await ConnectAsync(service, "502", "second_bot");

        (await ActiveBotsAsync(Channel)).Should().Equal("second_bot");
        Result<BotStatusDto> status = await service.GetChannelBotStatusAsync(Channel);
        status.Value.Login.Should().Be("second_bot");
        await _vault
            .DidNotReceive()
            .RevokeConnectionAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Connecting_the_first_bot_again_brings_it_back_alone()
    {
        AuthService service = Service();

        await ConnectAsync(service, "501", "first_bot");
        await ConnectAsync(service, "502", "second_bot");
        await ConnectAsync(service, "501", "first_bot");

        (await ActiveBotsAsync(Channel)).Should().Equal("first_bot");
    }

    [Fact]
    public async Task A_replaced_bot_no_longer_points_at_the_connection_of_the_new_one()
    {
        AuthService service = Service();
        await ConnectAsync(service, "501", "first_bot");
        BotAccount first = await _db.BotAccounts.SingleAsync(b => b.BotUserId == "501");
        Authorize(OtherChannel, first.Id);

        await ConnectAsync(service, "502", "second_bot");

        first.ConnectionId.Should().BeNull("the other channel must never speak as the new bot");
        (await ActiveBotsAsync(OtherChannel)).Should().Equal("first_bot");
    }

    [Fact]
    public async Task One_disconnect_ends_every_own_bot_a_channel_still_has()
    {
        BotAccount first = SeedBot("501", "first_bot");
        BotAccount second = SeedBot("502", "second_bot");
        Authorize(Channel, first.Id);
        Authorize(Channel, second.Id);

        Result result = await Service().DisconnectChannelBotAsync(Channel);

        result.IsSuccess.Should().BeTrue();
        (await ActiveBotsAsync(Channel)).Should().BeEmpty();
        await _vault
            .Received(1)
            .RevokeConnectionAsync(
                ChannelConnection,
                "channel_bot_disconnect",
                Arg.Any<CancellationToken>()
            );
        _bus.Published.OfType<BotAccountDisconnectedEvent>()
            .Select(e => e.BotAccountId)
            .Should()
            .BeEquivalentTo([first.Id, second.Id]);
    }

    [Fact]
    public async Task The_choice_is_stored_with_the_bot_and_again_with_the_shared_one()
    {
        await SeedChannelAsync();
        AuthService service = Service();

        await ConnectAsync(service, "501", "first_bot");
        string? afterConnect = await ChoiceAsync();
        await service.DisconnectChannelBotAsync(Channel);
        string? afterDisconnect = await ChoiceAsync();

        afterConnect.Should().Be("own");
        afterDisconnect.Should().Be("shared");
    }

    [Fact]
    public async Task A_channel_without_an_own_bot_can_choose_the_shared_one()
    {
        await SeedChannelAsync();

        Result result = await Service().DisconnectChannelBotAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await ChoiceAsync()).Should().Be("shared");
        _bus.Published.OfType<BotAccountDisconnectedEvent>().Should().BeEmpty();
    }

    private async Task SeedChannelAsync()
    {
        _db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Guid.NewGuid(),
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "181",
                ExternalChannelId = "181",
            }
        );
        await _db.SaveChangesAsync();
    }

    private Task<string?> ChoiceAsync() =>
        _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == Channel)
            .Select(c => c.BotChoice)
            .SingleAsync();

    private static async Task ConnectAsync(AuthService service, string userId, string login)
    {
        Result<BotStatusDto> connected = await service.EstablishChannelBotAsync(
            Channel,
            new(userId, login, login, null, ""),
            new("access", "refresh", DateTime.UtcNow.AddHours(4), ["user:write:chat"])
        );
        connected.IsSuccess.Should().BeTrue(connected.ErrorMessage);
    }

    private Task<List<string>> ActiveBotsAsync(Guid channel) =>
        _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == channel && a.IsActive && a.DeletedAt == null)
            .Join(_db.BotAccounts, a => a.BotAccountId, b => b.Id, (_, b) => b.BotUsername)
            .ToListAsync();

    private BotAccount SeedBot(string userId, string login)
    {
        BotAccount bot = new()
        {
            Id = Guid.NewGuid(),
            IdentityType = AuthEnums.BotIdentityType.Custom,
            Platform = AuthEnums.Platform.Twitch,
            BotUserId = userId,
            BotUsername = login,
            IsActive = true,
            ConnectionId = ChannelConnection,
        };
        _db.BotAccounts.Add(bot);
        _db.SaveChanges();
        return bot;
    }

    private void Authorize(Guid channel, Guid botAccountId)
    {
        _db.ChannelBotAuthorizations.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                BotAccountId = botAccountId,
                AuthorizedAt = DateTime.UtcNow,
                IsActive = true,
            }
        );
        _db.SaveChanges();
    }

    private AuthService Service()
    {
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(_db, out _);
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Twitch:ClientId"] = "cid" })
            .Build();
        return new(
            _db,
            Substitute.For<ITwitchAuthService>(),
            Substitute.For<ITwitchDeviceCodeService>(),
            _vault,
            Substitute.For<ISessionService>(),
            Substitute.For<ISessionRevocationService>(),
            _bus,
            AuthTestBuilder.CredentialsProvider(_db, protector, config),
            Substitute.For<IHttpClientFactory>(),
            config,
            new(DeploymentMode.SelfHostLite),
            TimeProvider.System,
            new(),
            Substitute.For<IPlatformOwnerPrincipalMinter>(),
            Substitute.For<IBillingTierService>(),
            NullLogger<AuthService>.Instance
        );
    }
}
