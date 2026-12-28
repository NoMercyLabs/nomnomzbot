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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.MediaShare.Builtins;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

/// <summary>
/// A paid media request typed in Kick chat follows the settings of the streamer's main channel, waits in its
/// queue and is paid from, and back to, its wallet.
/// </summary>
public sealed class LinkedChannelMediaTests : IDisposable
{
    private const string Clip = "https://clips.twitch.tv/CleverClipSlug";
    private const string KickId = "k-77";

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public LinkedChannelMediaTests()
    {
        IMediaSourceResolver sources = Substitute.For<IMediaSourceResolver>();
        sources
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ResolvedMedia(
                        MediaShareSourceType.TwitchClip,
                        "CleverClipSlug",
                        "A funny moment",
                        30,
                        ThumbnailUrl: null
                    )
                )
            );
        _money = new(services =>
        {
            services.AddSingleton(sources);
            services.AddSingleton<IBuiltinResponseComposer>(TestBuiltinComposer.Create());
            services.AddScoped<IMediaShareService, MediaShareService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _money.AddLinkedKickChannel();
        _viewer = _money.AddViewer("9001");
        _money.Db.UserIdentities.Add(
            new()
            {
                UserId = _viewer,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = KickId,
                ProviderUsername = "kicker",
                LinkedAt = MoneyHistoryFixture.Now,
            }
        );
        _money.Db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                IsEnabled = true,
                RequireApproval = false,
                MaxDurationSeconds = 180,
                EntryCost = 40,
                MaxQueueLength = 5,
            }
        );
        _money.Db.SaveChanges();
    }

    public void Dispose() => _money.Dispose();

    [Theory]
    [InlineData("media")]
    [InlineData("play")]
    public async Task A_paid_request_from_Kick_chat_and_its_refund_move_the_main_wallet(
        string command
    )
    {
        using IServiceScope scope = _money.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        IBuiltinCommand builtin = command switch
        {
            "media" => ActivatorUtilities.CreateInstance<MediaBuiltin>(services),
            _ => ActivatorUtilities.CreateInstance<PlayBuiltin>(services),
        };

        await builtin.ExecuteAsync(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.KickChannel,
                ConfigBroadcasterId = MoneyHistoryFixture.Channel,
                TriggeringUserId = KickId,
                TriggeringUserDisplayName = "Kicker",
                TriggeringUserLogin = "kicker",
                TriggeringPlatform = AuthEnums.Platform.Kick,
                RoleLevel = 10,
                CommandPrefix = "!",
                Personality = PersonalityTone.Informative,
                Args = Clip,
            }
        );

        MediaShareRequest queued = await _money.Db.MediaShareRequests.AsNoTracking().SingleAsync();
        queued.BroadcasterId.Should().Be(MoneyHistoryFixture.Channel);
        queued.Provider.Should().Be(AuthEnums.Platform.Kick);
        _money.WalletOf(_viewer)!.Balance.Should().Be(60);

        await services
            .GetRequiredService<IMediaShareService>()
            .SkipAsync(MoneyHistoryFixture.Channel, queued.Id);

        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await KickBalancesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_paid_from_the_Kick_wallet_before_is_paid_back_to_that_wallet()
    {
        _money.EnableCurrency(MoneyHistoryFixture.KickChannel, startingBalance: 100);
        using IServiceScope scope = _money.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        Guid request = Guid.CreateVersion7();
        Result<CurrencyLedgerEntryDto> paid = await services
            .GetRequiredService<ICurrencyAccountService>()
            .PostLedgerEntryAsync(
                MoneyHistoryFixture.KickChannel,
                new(
                    _viewer,
                    -40,
                    nameof(CurrencyEntryType.SpendMedia),
                    nameof(CurrencyLedgerSourceType.MediaShare),
                    SourceId: request,
                    EventId: null,
                    Reason: "Media share entry",
                    ActorUserId: null,
                    IdempotencyKey: $"media-entry:{request}"
                )
            );
        _money.Db.MediaShareRequests.Add(
            new()
            {
                Id = request,
                BroadcasterId = MoneyHistoryFixture.KickChannel,
                RequesterUserId = _viewer,
                RequesterTwitchUserId = "hash",
                Provider = AuthEnums.Platform.Kick,
                SourceType = MediaShareSourceType.TwitchClip,
                SourceUrl = Clip,
                MediaRef = "CleverClipSlug",
                Status = MediaShareStatus.Approved,
                RequestedAt = MoneyHistoryFixture.Now,
                EntryCostLedgerEntryId = paid.Value.Id,
            }
        );
        await _money.Db.SaveChangesAsync();

        await services
            .GetRequiredService<IMediaShareService>()
            .SkipAsync(MoneyHistoryFixture.KickChannel, request);

        (await KickBalancesAsync()).Should().Equal(100);
        _money.WalletOf(_viewer).Should().BeNull();
    }

    [Fact]
    public async Task A_run_from_the_dashboard_of_the_Kick_channel_reads_the_main_channels_rows()
    {
        CurrentTenantService tenant = new();
        tenant.SetTenant(MoneyHistoryFixture.KickChannel);
        SqliteConnection connection = (SqliteConnection)_money.Db.Database.GetDbConnection();
        await using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options,
            tenant
        );

        (await db.CurrencyConfigs.AnyAsync()).Should().BeFalse();
        bool seen = await LinkedChannelRun.RunAsync(
            tenant,
            db,
            MoneyHistoryFixture.KickChannel,
            () => db.CurrencyConfigs.AnyAsync(),
            CancellationToken.None
        );

        seen.Should().BeTrue();
        tenant.BroadcasterId.Should().Be(MoneyHistoryFixture.KickChannel);
    }

    private Task<List<long>> KickBalancesAsync() =>
        _money
            .Db.CurrencyAccounts.AsNoTracking()
            .Where(wallet => wallet.BroadcasterId == MoneyHistoryFixture.KickChannel)
            .Select(wallet => wallet.Balance)
            .ToListAsync();
}
