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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// The steps that move points of a named viewer, on the real ledger: a trigger that arrives twice moves the
/// points once, and a step without a good amount moves nothing.
/// </summary>
public sealed class OncePerTriggerMoneyStepsTests : IDisposable
{
    private const string FirstId = "9001";
    private const string SecondId = "9002";
    private const string FirstMessage = "message-1";
    private const string SecondMessage = "message-2";
    private const long StartingBalance = 100;

    private static readonly Guid Step = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _first;
    private readonly Guid _second;

    // What the next runs know at their start.
    private readonly Dictionary<string, string> _startVariables = [];

    public OncePerTriggerMoneyStepsTests()
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                MoneyHistoryFixture.Channel,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));

        ITwitchUsersApi twitch = Substitute.For<ITwitchUsersApi>();
        twitch
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Result.Success<IReadOnlyList<TwitchUser>>([
                    .. call.Arg<IReadOnlyList<string>>().Select(OnTwitch),
                ])
            );

        _money = new(services =>
        {
            services.AddSingleton(twitch);
            services.AddSingleton(roles);
            services.AddSingleton(Substitute.For<ITwitchModeratorsApi>());
            services.AddSingleton(Substitute.For<IModerationService>());
            services.AddSingleton(Substitute.For<IModerationListService>());
            services.AddSingleton(Substitute.For<IMentionTargetResolver>());
            services.AddSingleton(Substitute.For<IActingModeratorResolverService>());
            services.AddSingleton(new Lazy<ICommandInvoker>(Substitute.For<ICommandInvoker>()));
            services.AddSingleton<IOutboundSanctionAccessor, OutboundSanctionAccessor>();
            services.AddSingleton<ILogger<CatalogService>>(NullLogger<CatalogService>.Instance);
            services.AddScoped<IPipelinePersonService, PipelinePersonService>();
            services.AddScoped<ISavingsJarService, SavingsJarService>();
            services.AddScoped<ICatalogService, CatalogService>();
        });
        _money.EnableCurrency(startingBalance: StartingBalance);
        _first = _money.AddViewer(FirstId);
        _second = _money.AddViewer(SecondId);
    }

    public void Dispose() => _money.Dispose();

    [Theory]
    [InlineData("give", 125, 150)]
    [InlineData("take", 75, 50)]
    public async Task Adjust_moves_the_points_once_per_message(
        string direction,
        long afterOne,
        long afterTwo
    )
    {
        (string, object)[] step = [("user_id", FirstId), ("direction", direction), ("amount", 25)];

        ActionResult paid = await RunAsync<AdjustCurrencyAction>(FirstMessage, step);
        ActionResult repeat = await RunAsync<AdjustCurrencyAction>(FirstMessage, step);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        repeat.Succeeded.Should().BeFalse();
        BalanceOf(_first).Should().Be(afterOne);

        ActionResult next = await RunAsync<AdjustCurrencyAction>(SecondMessage, step);

        next.Succeeded.Should().BeTrue(next.ErrorMessage);
        BalanceOf(_first).Should().Be(afterTwo, "another message is another trigger");
    }

    [Fact]
    public async Task Transfer_moves_the_points_once_per_message()
    {
        (string, object)[] step =
        [
            ("from_user_id", FirstId),
            ("to_user_id", SecondId),
            ("amount", 25),
        ];

        ActionResult paid = await RunAsync<TransferCurrencyAction>(FirstMessage, step);
        ActionResult repeat = await RunAsync<TransferCurrencyAction>(FirstMessage, step);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        repeat.Succeeded.Should().BeFalse();
        BalanceOf(_first).Should().Be(75);
        BalanceOf(_second).Should().Be(125);

        ActionResult next = await RunAsync<TransferCurrencyAction>(SecondMessage, step);

        next.Succeeded.Should().BeTrue(next.ErrorMessage);
        BalanceOf(_first).Should().Be(50);
        BalanceOf(_second).Should().Be(150);
    }

    [Fact]
    public async Task Jar_withdraw_pays_once_per_message_and_a_repeat_leaves_the_jar_as_it_was()
    {
        Guid jar = await AddJarAsync(balance: 80);
        (string, object)[] step =
        [
            ("jar_id", jar.ToString()),
            ("user_id", FirstId),
            ("amount", 30),
        ];

        ActionResult paid = await RunAsync<JarWithdrawAction>(FirstMessage, step);
        ActionResult repeat = await RunAsync<JarWithdrawAction>(FirstMessage, step);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        repeat.Succeeded.Should().BeFalse();
        BalanceOf(_first).Should().Be(130);
        (await JarBalanceAsync()).Should().Be(50);
        (await _money.Db.JarContributions.CountAsync()).Should().Be(1);

        ActionResult next = await RunAsync<JarWithdrawAction>(SecondMessage, step);

        next.Succeeded.Should().BeTrue(next.ErrorMessage);
        BalanceOf(_first).Should().Be(160);
        (await JarBalanceAsync()).Should().Be(20);
    }

    [Fact]
    public async Task Refund_pays_a_purchase_back_once_also_for_another_message()
    {
        long purchase = await AddPurchaseAsync(cost: 40);
        (string, object)[] step = [("purchase_id", purchase.ToString())];

        ActionResult paid = await RunAsync<RefundPurchaseAction>(FirstMessage, step);
        ActionResult repeat = await RunAsync<RefundPurchaseAction>(FirstMessage, step);
        ActionResult later = await RunAsync<RefundPurchaseAction>(SecondMessage, step);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        repeat.Succeeded.Should().BeFalse();
        later.Succeeded.Should().BeFalse();
        BalanceOf(_first).Should().Be(140);
    }

    [Fact]
    public async Task Refund_without_a_purchase_never_picks_the_last_one()
    {
        await AddPurchaseAsync(cost: 40);

        ActionResult result = await RunAsync<RefundPurchaseAction>(FirstMessage);

        result.Succeeded.Should().BeFalse();
        await NothingMovedAsync();
    }

    [Fact]
    public async Task Purchase_buys_once_per_message_and_a_repeat_leaves_the_stock_as_it_was()
    {
        (string, object)[] step = [("item_id", await AddItemAsync(cost: 40, stock: 5))];

        ActionResult paid = await RunAsync<PurchaseItemAction>(FirstMessage, step);
        ActionResult repeat = await RunAsync<PurchaseItemAction>(FirstMessage, step);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        repeat.Succeeded.Should().BeFalse();
        await BoughtAsync(purchases: 1, balance: 60, stock: 4);

        ActionResult next = await RunAsync<PurchaseItemAction>(SecondMessage, step);

        next.Succeeded.Should().BeTrue(next.ErrorMessage);
        await BoughtAsync(purchases: 2, balance: 20, stock: 3);
    }

    [Fact]
    public async Task Purchase_without_enough_points_pays_nothing_and_gives_nothing()
    {
        (string, object)[] step = [("item_id", await AddItemAsync(cost: 60, stock: 5))];
        await RunAsync<PurchaseItemAction>(FirstMessage, step);

        ActionResult refused = await RunAsync<PurchaseItemAction>(SecondMessage, step);

        refused.ErrorCode.Should().Be("INSUFFICIENT_FUNDS");
        await BoughtAsync(purchases: 1, balance: 40, stock: 4);
    }

    [Theory]
    [InlineData(1, 0, "OUT_OF_STOCK")]
    [InlineData(5, 60, "ON_COOLDOWN")]
    public async Task Purchase_the_store_refuses_takes_nothing(
        int stock,
        int cooldownSeconds,
        string reason
    )
    {
        string item = await AddItemAsync(cost: 40, stock, cooldownSeconds);
        await RunAsync<PurchaseItemAction>(FirstMessage, ("item_id", item));

        ActionResult refused = await RunAsync<PurchaseItemAction>(SecondMessage, ("item_id", item));

        refused.ErrorCode.Should().Be(reason);
        await BoughtAsync(purchases: 1, balance: 60, stock: stock - 1);
    }

    [Fact]
    public async Task Purchase_in_a_run_that_a_store_item_started_buys_nothing()
    {
        string item = await AddItemAsync(cost: 10, stock: 5);
        _startVariables["catalog.purchase.id"] = "42";

        ActionResult refused = await RunAsync<PurchaseItemAction>(FirstMessage, ("item_id", item));

        refused.Succeeded.Should().BeFalse();
        (await _money.Db.CatalogPurchases.AnyAsync()).Should().BeFalse();
        await NothingMovedAsync();
    }

    [Fact]
    public async Task A_frozen_wallet_takes_no_points_until_it_is_unfrozen()
    {
        (string, object)[] give = [("user_id", FirstId), ("direction", "give"), ("amount", 25)];
        // The first payment opens the wallet: there is nothing to freeze before that.
        await RunAsync<AdjustCurrencyAction>("message-0", give);

        await RunAsync<FreezeWalletAction>(FirstMessage, ("user_id", FirstId), ("state", "freeze"));
        // The same message again must not turn the freeze around.
        await RunAsync<FreezeWalletAction>(FirstMessage, ("user_id", FirstId), ("state", "freeze"));
        ActionResult refused = await RunAsync<AdjustCurrencyAction>(FirstMessage, give);

        refused.Succeeded.Should().BeFalse();
        _money.WalletOf(_first)!.IsFrozen.Should().BeTrue();
        BalanceOf(_first).Should().Be(125);

        await RunAsync<FreezeWalletAction>(
            SecondMessage,
            ("user_id", FirstId),
            ("state", "unfreeze")
        );
        ActionResult paid = await RunAsync<AdjustCurrencyAction>(SecondMessage, give);

        paid.Succeeded.Should().BeTrue(paid.ErrorMessage);
        BalanceOf(_first).Should().Be(150);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("2.5")]
    public async Task Adjust_without_a_good_amount_moves_nothing(string? amount)
    {
        ActionResult result = await RunAsync<AdjustCurrencyAction>(
            FirstMessage,
            WithAmount(amount, ("user_id", FirstId), ("direction", "give"))
        );

        result.Succeeded.Should().BeFalse();
        await NothingMovedAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task Transfer_without_a_good_amount_moves_nothing(string? amount)
    {
        ActionResult result = await RunAsync<TransferCurrencyAction>(
            FirstMessage,
            WithAmount(amount, ("from_user_id", FirstId), ("to_user_id", SecondId))
        );

        result.Succeeded.Should().BeFalse();
        await NothingMovedAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task Jar_withdraw_without_a_good_amount_moves_nothing(string? amount)
    {
        Guid jar = await AddJarAsync(balance: 80);

        ActionResult result = await RunAsync<JarWithdrawAction>(
            FirstMessage,
            WithAmount(amount, ("jar_id", jar.ToString()), ("user_id", FirstId))
        );

        result.Succeeded.Should().BeFalse();
        (await JarBalanceAsync()).Should().Be(80);
        await NothingMovedAsync();
    }

    private static TwitchUser OnTwitch(string id) =>
        new(
            id,
            $"viewer{id}",
            $"viewer{id}",
            Type: string.Empty,
            BroadcasterType: string.Empty,
            Description: string.Empty,
            ProfileImageUrl: string.Empty,
            OfflineImageUrl: string.Empty,
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );

    private static (string, object)[] WithAmount(
        string? amount,
        params (string, object)[] parameters
    ) =>
        amount switch
        {
            null => parameters,
            _ => [.. parameters, ("amount", amount)],
        };

    private long BalanceOf(Guid viewer) => _money.WalletOf(viewer)!.Balance;

    private Task<long> JarBalanceAsync() =>
        _money.Db.SavingsJars.AsNoTracking().Select(jar => jar.Balance).SingleAsync();

    private async Task NothingMovedAsync() =>
        (await _money.Db.CurrencyLedgerEntries.AnyAsync()).Should().BeFalse();

    // The viewer who starts the runs is the one who buys.
    private async Task BoughtAsync(int purchases, long balance, int stock)
    {
        (await _money.Db.CatalogPurchases.CountAsync()).Should().Be(purchases);
        BalanceOf(_second).Should().Be(balance);
        CatalogItem item = await _money.Db.CatalogItems.AsNoTracking().SingleAsync();
        item.StockRemaining.Should().Be(stock);
    }

    private async Task<string> AddItemAsync(long cost, int stock, int cooldownSeconds = 0)
    {
        CatalogItem item = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            Name = "Air horn",
            NameNormalized = "air horn",
            SinkType = "none",
            Cost = cost,
            IsEnabled = true,
            StockLimit = stock,
            StockRemaining = stock,
            CooldownSeconds = cooldownSeconds,
        };
        _money.Db.CatalogItems.Add(item);
        await _money.Db.SaveChangesAsync();
        return item.Id.ToString();
    }

    private async Task<Guid> AddJarAsync(long balance)
    {
        SavingsJar jar = new()
        {
            OwnerBroadcasterId = MoneyHistoryFixture.Channel,
            Name = "Pizza",
            IsOpen = true,
            Balance = balance,
        };
        _money.Db.SavingsJars.Add(jar);
        _money.Db.SavingsJarMemberships.Add(
            new()
            {
                JarId = jar.Id,
                MemberBroadcasterId = MoneyHistoryFixture.Channel,
                Role = JarRole.Owner,
                Status = JarMembershipStatus.Accepted,
            }
        );
        await _money.Db.SaveChangesAsync();
        return jar.Id;
    }

    private async Task<long> AddPurchaseAsync(long cost)
    {
        CatalogPurchase purchase = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            CatalogItemId = Guid.CreateVersion7(),
            BuyerAccountId = Guid.CreateVersion7(),
            BuyerUserId = _first,
            CostPaid = cost,
            ItemNameSnapshot = "Air horn",
            Status = CatalogPurchaseStatus.Completed,
            CreatedAt = MoneyHistoryFixture.Now,
        };
        _money.Db.CatalogPurchases.Add(purchase);
        await _money.Db.SaveChangesAsync();
        return purchase.Id;
    }

    // Each call is a new run in a new scope, as when the same trigger is delivered again.
    private async Task<ActionResult> RunAsync<TAction>(
        string messageId,
        params (string Key, object Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _money.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = SecondId,
            TriggeredByDisplayName = $"viewer{SecondId}",
            TriggeredByPlatform = AuthEnums.Platform.Twitch,
            MessageId = messageId,
            RawMessage = "!step",
            CurrentStepId = Step,
        };
        foreach ((string name, string value) in _startVariables)
            run.Variables[name] = value;

        return await action.ExecuteAsync(
            run,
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
