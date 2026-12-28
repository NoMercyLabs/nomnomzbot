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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Giveaways;

/// <summary>A paid giveaway entry takes the points and writes the entry together, or does neither.</summary>
public sealed class GiveawayEntryInOneStepTests : IDisposable
{
    private readonly MoneyHistoryFixture _money = new(services =>
    {
        services.AddSingleton(Substitute.For<IGiveawayFulfillment>());
        services.AddSingleton(Substitute.For<IAgeConsentService>());
        services.AddSingleton<ILogger<GiveawayService>>(NullLogger<GiveawayService>.Instance);
        services.AddScoped<GiveawayService>();
    });
    private readonly Guid _viewer;

    public GiveawayEntryInOneStepTests()
    {
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer("9001");
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task An_entry_that_cannot_be_written_leaves_the_points()
    {
        Guid giveaway = await AddGiveawayAsync(maxEntries: 1);
        await OpenWalletAsync();
        await _money.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER refuse BEFORE INSERT ON GiveawayEntries BEGIN SELECT RAISE(ABORT, 'stopped'); END;"
        );
        _money.Bus.Published.Clear();
        using IServiceScope scope = _money.Services.CreateScope();

        Func<Task> enter = () => EnterAsync(scope, giveaway);
        await enter.Should().ThrowAsync<DbUpdateException>();

        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await _money.Db.CurrencyLedgerEntries.AsNoTracking().AnyAsync(entry => entry.Amount < 0))
            .Should()
            .BeFalse();
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_last_ticket_goes_once_and_is_paid_once()
    {
        Guid giveaway = await AddGiveawayAsync(maxEntries: 2);
        using IServiceScope first = _money.Services.CreateScope();
        using IServiceScope second = _money.Services.CreateScope();
        (await EnterAsync(first, giveaway)).IsSuccess.Should().BeTrue();
        // The second request has already seen one free ticket when the first one takes it.
        await second
            .ServiceProvider.GetRequiredService<AppDbContext>()
            .GiveawayEntries.SingleAsync();

        Result<GiveawayEntryDto> taken = await EnterAsync(first, giveaway);
        Result<GiveawayEntryDto> refused = await EnterAsync(second, giveaway);

        taken.IsSuccess.Should().BeTrue(taken.ErrorMessage);
        refused.ErrorCode.Should().Be("ALREADY_ENTERED");
        _money.WalletOf(_viewer)!.Balance.Should().Be(80, "two tickets of 10");
        GiveawayEntry stored = await _money.Db.GiveawayEntries.AsNoTracking().SingleAsync();
        stored.EntryCount.Should().Be(2);
        stored.TicketCount.Should().Be(2);
        stored.EntryCostLedgerEntryId.Should().NotBeNull();
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().HaveCount(2);
    }

    [Fact]
    public async Task An_entry_after_the_close_is_refused_and_not_paid()
    {
        Guid giveaway = await AddGiveawayAsync(maxEntries: 1);
        await OpenWalletAsync();
        using IServiceScope scope = _money.Services.CreateScope();
        // This request has already seen the giveaway open when it closes.
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Giveaways.SingleAsync();
        await _money.Db.Giveaways.ExecuteUpdateAsync(setters =>
            setters.SetProperty(row => row.Status, GiveawayStatus.Closed)
        );

        Result<GiveawayEntryDto> refused = await EnterAsync(scope, giveaway);

        refused.ErrorCode.Should().Be("GIVEAWAY_NOT_OPEN");
        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await _money.Db.GiveawayEntries.AnyAsync()).Should().BeFalse();
    }

    private Task<Result<GiveawayEntryDto>> EnterAsync(IServiceScope scope, Guid giveaway) =>
        scope
            .ServiceProvider.GetRequiredService<GiveawayService>()
            .EnterAsync(
                MoneyHistoryFixture.Channel,
                giveaway,
                _viewer,
                new EntrantAccount(AuthEnums.Platform.Twitch, "9001")
            );

    private async Task OpenWalletAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(MoneyHistoryFixture.Channel, _viewer);
    }

    private async Task<Guid> AddGiveawayAsync(int maxEntries)
    {
        Giveaway giveaway = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            Title = "Drop",
            EntryMode = GiveawayEntryMode.Keyword,
            Keyword = "!win",
            PrizeMode = GiveawayPrizeMode.Announce,
            Status = GiveawayStatus.Open,
            EntryCost = 10,
            MaxEntriesPerUser = maxEntries,
        };
        _money.Db.Giveaways.Add(giveaway);
        await _money.Db.SaveChangesAsync();
        return giveaway.Id;
    }
}
