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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A store purchase takes the points, the stock and writes the purchase together or not at all, and the points
/// steps of a run from Kick chat use the wallet of the streamer's main channel.
/// </summary>
public sealed class PurchaseInOneStepTests : IDisposable
{
    private const string ChatterId = "9001";
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");
    private static readonly Guid KickChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public PurchaseInOneStepTests()
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));
        _money = new(services =>
        {
            services.AddSingleton(roles);
            services.AddSingleton(Substitute.For<ICommandInvoker>());
            services.AddSingleton<IOutboundSanctionAccessor, OutboundSanctionAccessor>();
            services.AddSingleton<ILogger<CatalogService>>(NullLogger<CatalogService>.Instance);
            services.AddScoped<ICatalogService, CatalogService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer(ChatterId);
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task A_purchase_row_that_cannot_be_written_leaves_the_points_and_the_stock()
    {
        Guid item = await AddItemAsync(stock: 5);
        await OpenWalletAsync(_viewer);
        await _money.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER refuse BEFORE INSERT ON CatalogPurchases BEGIN SELECT RAISE(ABORT, 'stopped'); END;"
        );
        _money.Bus.Published.Clear();

        using (IServiceScope scope = _money.Services.CreateScope())
        {
            Func<Task> buy = () => Store(scope).PurchaseAsync(Main, Buy(item, _viewer));
            await buy.Should().ThrowAsync<DbUpdateException>();
        }

        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await StockAsync()).Should().Be(5);
        (await _money.Db.CurrencyLedgerEntries.AsNoTracking().CountAsync(e => e.Amount < 0))
            .Should()
            .Be(0);
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_last_item_goes_to_one_buyer_and_the_other_keeps_the_points()
    {
        Guid item = await AddItemAsync(stock: 1);
        Guid second = _money.AddViewer("9002");
        await OpenWalletAsync(second);
        using IServiceScope firstScope = _money.Services.CreateScope();
        using IServiceScope secondScope = _money.Services.CreateScope();
        // The second buyer has already seen the item in stock when the first one buys it.
        await Store(secondScope).GetItemAsync(Main, item);
        await secondScope
            .ServiceProvider.GetRequiredService<Infrastructure.Platform.Persistence.AppDbContext>()
            .CatalogItems.SingleAsync();

        Result<CatalogPurchaseDto> sold = await Store(firstScope)
            .PurchaseAsync(Main, Buy(item, _viewer));
        Result<CatalogPurchaseDto> refused = await Store(secondScope)
            .PurchaseAsync(Main, Buy(item, second));

        sold.IsSuccess.Should().BeTrue(sold.ErrorMessage);
        refused.ErrorCode.Should().Be("OUT_OF_STOCK");
        _money.WalletOf(_viewer)!.Balance.Should().Be(60);
        _money.WalletOf(second)!.Balance.Should().Be(100);
        (await StockAsync()).Should().Be(0);
        (await _money.Db.CatalogPurchases.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task The_same_purchase_sent_twice_is_paid_once()
    {
        Guid item = await AddItemAsync(stock: 5);
        PurchaseRequest request = Buy(item, _viewer) with { IdempotencyKey = "press-1" };
        using IServiceScope scope = _money.Services.CreateScope();

        Result<CatalogPurchaseDto> first = await Store(scope).PurchaseAsync(Main, request);
        Result<CatalogPurchaseDto> again = await Store(scope).PurchaseAsync(Main, request);

        again.Value.Id.Should().Be(first.Value.Id);
        _money.WalletOf(_viewer)!.Balance.Should().Be(60);
        (await StockAsync()).Should().Be(4);
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Steps_from_Kick_chat_use_the_store_and_the_wallet_of_the_main_channel()
    {
        await AddLinkedChannelsAsync();
        Guid item = await AddItemAsync(stock: 5);

        ActionResult granted = await RunFromKickAsync<GrantCurrencyAction>(("amount", 50));
        ActionResult bought = await RunFromKickAsync<PurchaseItemAction>(
            ("item_id", item.ToString())
        );
        ActionResult balance = await RunFromKickAsync<CheckBalanceAction>();

        granted.Succeeded.Should().BeTrue(granted.ErrorMessage);
        bought.Succeeded.Should().BeTrue(bought.ErrorMessage);
        balance.Output.Should().Be("110", "100 + 50 - 40");
        _money.WalletOf(_viewer)!.Balance.Should().Be(110);
        (await _money.Db.CurrencyAccounts.AnyAsync(a => a.BroadcasterId == KickChannel))
            .Should()
            .BeFalse();
    }

    private static Guid Main => MoneyHistoryFixture.Channel;

    private static ICatalogService Store(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ICatalogService>();

    private static PurchaseRequest Buy(Guid item, Guid buyer) =>
        new(item, buyer, InputArgs: null, RoleLevel: 0, IdempotencyKey: null);

    private Task<int?> StockAsync() =>
        _money.Db.CatalogItems.AsNoTracking().Select(i => i.StockRemaining).SingleAsync();

    private async Task OpenWalletAsync(Guid viewer)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(Main, viewer);
    }

    private async Task<Guid> AddItemAsync(int stock)
    {
        CatalogItem item = new()
        {
            BroadcasterId = Main,
            Name = "Horn",
            NameNormalized = "horn",
            SinkType = "none",
            Cost = 40,
            IsEnabled = true,
            Permission = "Everyone",
            StockLimit = stock,
            StockRemaining = stock,
        };
        _money.Db.CatalogItems.Add(item);
        await _money.Db.SaveChangesAsync();
        return item.Id;
    }

    private async Task AddLinkedChannelsAsync()
    {
        foreach (
            (Guid id, string provider) in new[]
            {
                (Main, AuthEnums.Platform.Twitch),
                (KickChannel, AuthEnums.Platform.Kick),
            }
        )
            _money.Db.Channels.Add(
                new()
                {
                    Id = id,
                    OwnerUserId = Owner,
                    Provider = provider,
                    ExternalChannelId = id.ToString(),
                    Name = id.ToString(),
                    NameNormalized = id.ToString(),
                }
            );
        await _money.Db.SaveChangesAsync();
    }

    private async Task<ActionResult> RunFromKickAsync<TAction>(
        params (string Key, object Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _money.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        return await action.ExecuteAsync(
            new()
            {
                BroadcasterId = KickChannel,
                TriggeredByUserId = _viewer.ToString(),
                TriggeredByDisplayName = "viewer",
                MessageId = "m1",
                RawMessage = "!step",
            },
            new()
            {
                Type = action.ActionType,
                Parameters = parameters.ToDictionary(
                    parameter => parameter.Key,
                    parameter => JsonSerializer.SerializeToElement(parameter.Value)
                ),
            }
        );
    }
}
