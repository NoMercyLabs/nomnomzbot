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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using FakeTimeProvider = Microsoft.Extensions.Time.Testing.FakeTimeProvider;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// Proves the catalog / redemption surface (economy.md §3.4) against the real SQLite ledger harness: create +
/// duplicate rejection; a purchase enforces permission / stock / cooldown / funds, debits the buyer, records a
/// completed purchase, decrements stock, and emits the purchase event; and a refund credits back, restores
/// stock, and writes an append-only refunded row.
/// </summary>
public sealed class CatalogServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid Buyer = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private static (CatalogService Sut, EventStoreTestDbContext Db, RecordingEventBus Bus) New(
        SqliteTestDatabase database,
        long startingBalance = 100
    )
    {
        EventStoreTestDbContext db = database.NewContext();
        db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = startingBalance,
            }
        );
        db.SaveChanges();
        EventStoreTestUnitOfWork uow = new(db);
        TenantSequenceAllocator allocator = new(db);
        RecordingEventBus bus = new();
        CurrencyAccountService accounts = new(db, allocator, uow, bus, Clock);
        CatalogService sut = new(
            db,
            accounts,
            bus,
            Clock,
            new(Substitute.For<ICommandInvoker>()),
            new OutboundSanctionAccessor(),
            NullLogger<CatalogService>.Instance
        );
        return (sut, db, bus);
    }

    private static async Task<Guid> CreateAsync(
        CatalogService sut,
        string name = "Sound Alert",
        long cost = 30,
        string permission = "Everyone",
        int? stock = null,
        int cooldown = 0
    )
    {
        Result<CatalogItemDto> r = await sut.CreateItemAsync(
            Channel,
            new(
                name,
                null,
                "pipeline",
                cost,
                null,
                IsEnabled: true,
                permission,
                PipelineId: null,
                cooldown,
                CooldownPerUser: false,
                stock,
                MaxPerViewerPerStream: null,
                SortOrder: 0
            )
        );
        return r.Value.Id;
    }

    private static PurchaseRequest Buy(Guid itemId, int roleLevel = 0) =>
        new(itemId, Buyer, InputArgs: null, roleLevel, IdempotencyKey: null);

    [Fact]
    public async Task Create_rejects_a_duplicate_name()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);

        await CreateAsync(sut, name: "Sound Alert");
        Result<CatalogItemDto> dup = await sut.CreateItemAsync(
            Channel,
            new(
                "sound alert",
                null,
                "pipeline",
                10,
                null,
                true,
                "Everyone",
                null,
                0,
                false,
                null,
                null,
                0
            )
        );

        dup.ErrorCode.Should().Be("ALREADY_EXISTS");
    }

    [Fact]
    public async Task Create_refuses_a_pipeline_id_from_another_channel_and_persists_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "catalog_item",
            }
        );
        await db.SaveChangesAsync();

        Result<CatalogItemDto> result = await sut.CreateItemAsync(
            Channel,
            new(
                "Steal",
                null,
                "pipeline",
                10,
                null,
                true,
                "Everyone",
                foreignPipelineId,
                0,
                false,
                null,
                null,
                0
            )
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        (await db.CatalogItems.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Update_refuses_a_pipeline_id_from_another_channel_and_leaves_the_item_unchanged()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid item = await CreateAsync(sut, name: "Sound Alert");
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "catalog_item",
            }
        );
        await db.SaveChangesAsync();

        Result<CatalogItemDto> result = await sut.UpdateItemAsync(
            Channel,
            item,
            new(null, null, null, null, null, null, foreignPipelineId, null, null, null, null, null)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        (await sut.GetItemAsync(Channel, item)).Value.PipelineId.Should().BeNull();
    }

    [Theory]
    [InlineData(null, 3, 2)] // an item that had no limit starts a full stock, then sells one
    [InlineData(5, 8, 6)] // one sold before the raise stays sold
    [InlineData(5, 5, 3)] // saving the same limit never refills the stock
    public async Task Update_of_the_stock_limit_keeps_what_was_sold_and_the_item_for_sale(
        int? before,
        int after,
        int expectedRemaining
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 10, stock: before);
        (await sut.PurchaseAsync(Channel, Buy(item))).IsSuccess.Should().BeTrue();

        await sut.UpdateItemAsync(
            Channel,
            item,
            new(null, null, null, null, null, null, null, null, null, after, null, null)
        );
        Result<CatalogPurchaseDto> purchase = await sut.PurchaseAsync(Channel, Buy(item));

        purchase.IsSuccess.Should().BeTrue(purchase.ErrorMessage);
        (await sut.GetItemAsync(Channel, item)).Value.StockRemaining.Should().Be(expectedRemaining);
    }

    [Fact]
    public async Task Purchase_debits_records_and_decrements_stock()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, RecordingEventBus bus) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, stock: 5);

        Result<CatalogPurchaseDto> purchase = await sut.PurchaseAsync(Channel, Buy(item));

        purchase.IsSuccess.Should().BeTrue(purchase.ErrorMessage);
        purchase.Value.Status.Should().Be("Completed");
        purchase.Value.CostPaid.Should().Be(30);
        (
            await new CurrencyAccountService(
                db,
                new TenantSequenceAllocator(db),
                new EventStoreTestUnitOfWork(db),
                bus,
                Clock
            ).GetBalanceAsync(Channel, Buyer)
        )
            .Value.Should()
            .Be(70); // 100 - 30
        (await sut.GetItemAsync(Channel, item)).Value.StockRemaining.Should().Be(4);
        bus.Published.OfType<CatalogItemPurchasedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Purchase_blocked_below_the_permission_level()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 0, permission: "Subscriber"); // level 2

        Result<CatalogPurchaseDto> result = await sut.PurchaseAsync(Channel, Buy(item));

        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task Purchase_is_out_of_stock_when_depleted()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 0, stock: 1);

        (await sut.PurchaseAsync(Channel, Buy(item))).IsSuccess.Should().BeTrue();
        (await sut.PurchaseAsync(Channel, Buy(item))).ErrorCode.Should().Be("OUT_OF_STOCK");
    }

    [Fact]
    public async Task Purchase_respects_the_cooldown()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 0, cooldown: 60);

        (await sut.PurchaseAsync(Channel, Buy(item))).IsSuccess.Should().BeTrue();
        (await sut.PurchaseAsync(Channel, Buy(item))).ErrorCode.Should().Be("ON_COOLDOWN");
    }

    [Fact]
    public async Task Purchase_bubbles_insufficient_funds()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database, startingBalance: 10);
        Guid item = await CreateAsync(sut, cost: 50);

        (await sut.PurchaseAsync(Channel, Buy(item))).ErrorCode.Should().Be("INSUFFICIENT_FUNDS");
    }

    [Fact]
    public async Task Refund_credits_back_restores_stock_and_records_a_refunded_row()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, RecordingEventBus bus) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, stock: 5);
        Result<CatalogPurchaseDto> purchase = await sut.PurchaseAsync(Channel, Buy(item));

        Result<CatalogPurchaseDto> refund = await sut.RefundPurchaseAsync(
            Channel,
            purchase.Value.Id,
            new("changed mind", Buyer)
        );

        refund.IsSuccess.Should().BeTrue(refund.ErrorMessage);
        refund.Value.Status.Should().Be("Refunded");
        (
            await new CurrencyAccountService(
                db,
                new TenantSequenceAllocator(db),
                new EventStoreTestUnitOfWork(db),
                bus,
                Clock
            ).GetBalanceAsync(Channel, Buyer)
        )
            .Value.Should()
            .Be(100); // refunded back to start
        (await sut.GetItemAsync(Channel, item)).Value.StockRemaining.Should().Be(5);
        bus.Published.OfType<CatalogPurchaseRefundedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Purchase_enforces_the_per_viewer_per_stream_limit()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        db.Streams.Add(
            new()
            {
                Id = "s1",
                ChannelId = Channel,
                StartedAt = new DateTimeOffset(2026, 6, 21, 11, 0, 0, TimeSpan.Zero),
            }
        );
        db.SaveChanges();
        Result<CatalogItemDto> created = await sut.CreateItemAsync(
            Channel,
            new(
                "Hydrate",
                null,
                "pipeline",
                0,
                null,
                true,
                "Everyone",
                null,
                0,
                false,
                null,
                MaxPerViewerPerStream: 1,
                0
            )
        );
        Guid item = created.Value.Id;

        (await sut.PurchaseAsync(Channel, Buy(item))).IsSuccess.Should().BeTrue();
        (await sut.PurchaseAsync(Channel, Buy(item))).ErrorCode.Should().Be("PER_STREAM_LIMIT");
    }

    [Fact]
    public async Task A_refunded_purchase_still_counts_toward_the_cooldown_and_the_stream_limit()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        db.Streams.Add(
            new()
            {
                Id = "s1",
                ChannelId = Channel,
                StartedAt = new DateTimeOffset(2026, 6, 21, 11, 0, 0, TimeSpan.Zero),
            }
        );
        await db.SaveChangesAsync();
        Guid cooling = await CreateAsync(sut, cost: 10, cooldown: 60);
        Result<CatalogItemDto> twicePerStream = await sut.CreateItemAsync(
            Channel,
            new(
                "Hydrate",
                null,
                "pipeline",
                10,
                null,
                true,
                "Everyone",
                null,
                0,
                false,
                null,
                MaxPerViewerPerStream: 2,
                0
            )
        );
        Guid limited = twicePerStream.Value.Id;

        long coolingPurchase = (await sut.PurchaseAsync(Channel, Buy(cooling))).Value.Id;
        long limitedPurchase = (await sut.PurchaseAsync(Channel, Buy(limited))).Value.Id;
        await sut.RefundPurchaseAsync(Channel, coolingPurchase, new("sorry", Buyer));
        await sut.RefundPurchaseAsync(Channel, limitedPurchase, new("sorry", Buyer));

        (await sut.PurchaseAsync(Channel, Buy(cooling))).ErrorCode.Should().Be("ON_COOLDOWN");
        // The refund row itself is no sale, so the second of two is still for sale and the third is not.
        (await sut.PurchaseAsync(Channel, Buy(limited)))
            .IsSuccess.Should()
            .BeTrue();
        (await sut.PurchaseAsync(Channel, Buy(limited))).ErrorCode.Should().Be("PER_STREAM_LIMIT");
    }

    [Fact]
    public async Task Purchase_is_idempotent_per_key()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, RecordingEventBus bus) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, stock: 5);
        PurchaseRequest request = new(
            item,
            Buyer,
            InputArgs: null,
            RoleLevel: 0,
            IdempotencyKey: "k1"
        );

        Result<CatalogPurchaseDto> first = await sut.PurchaseAsync(Channel, request);
        Result<CatalogPurchaseDto> retry = await sut.PurchaseAsync(Channel, request);

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        retry.Value.Id.Should().Be(first.Value.Id); // the original, not a new purchase
        (
            await new CurrencyAccountService(
                db,
                new TenantSequenceAllocator(db),
                new EventStoreTestUnitOfWork(db),
                bus,
                Clock
            ).GetBalanceAsync(Channel, Buyer)
        )
            .Value.Should()
            .Be(70); // charged once: 100 - 30
        db.CatalogPurchases.Count(p => p.IdempotencyKey == "k1").Should().Be(1);
    }

    private static async Task<long> BalanceAsync(EventStoreTestDbContext db)
    {
        CurrencyAccountService accounts = new(
            db,
            new TenantSequenceAllocator(db),
            new EventStoreTestUnitOfWork(db),
            new RecordingEventBus(),
            Clock
        );
        return (await accounts.GetBalanceAsync(Channel, Buyer)).Value;
    }

    [Theory]
    [InlineData("Subscriber", 2, 0)]
    [InlineData("Vip", 4, 2)]
    [InlineData("Artist", 6, 4)]
    [InlineData("Moderator", 10, 6)]
    [InlineData("LeadModerator", 20, 10)]
    [InlineData("Editor", 30, 20)]
    [InlineData("Broadcaster", 40, 30)]
    public async Task A_role_limit_refuses_the_role_below_and_sells_to_the_role_itself(
        string permission,
        int level,
        int levelBelow
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, permission: permission);

        Result<CatalogPurchaseDto> below = await sut.PurchaseAsync(Channel, Buy(item, levelBelow));
        int soldBelow = await db.CatalogPurchases.CountAsync();
        Result<CatalogPurchaseDto> own = await sut.PurchaseAsync(Channel, Buy(item, level));

        below.ErrorCode.Should().Be("FORBIDDEN");
        soldBelow.Should().Be(0);
        own.IsSuccess.Should().BeTrue(own.ErrorMessage);
        (await BalanceAsync(db)).Should().Be(70);
    }

    [Fact]
    public async Task An_item_for_everyone_sells_at_the_lowest_level()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, _, _) = New(database);
        Guid item = await CreateAsync(sut, permission: "Everyone");

        (await sut.PurchaseAsync(Channel, Buy(item))).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task A_stored_role_nobody_knows_refuses_every_buyer_and_moves_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid itemId = await CreateAsync(sut, stock: 5);
        (await db.CatalogItems.SingleAsync()).Permission = "Wizard";
        await db.SaveChangesAsync();

        Result<CatalogPurchaseDto> result = await sut.PurchaseAsync(Channel, Buy(itemId, 40));

        result.ErrorCode.Should().Be("FORBIDDEN");
        (await db.CatalogPurchases.CountAsync()).Should().Be(0);
        (await db.CurrencyLedgerEntries.CountAsync()).Should().Be(0);
        (await sut.GetItemAsync(Channel, itemId)).Value.StockRemaining.Should().Be(5);
    }

    [Fact]
    public async Task A_role_nobody_knows_is_refused_when_an_item_is_created_or_changed()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid itemId = await CreateAsync(sut, permission: "Vip");

        Result<CatalogItemDto> created = await sut.CreateItemAsync(
            Channel,
            new("Other", null, "none", 1, null, true, "Wizard", null, 0, false, null, null, 0)
        );
        Result<CatalogItemDto> changed = await sut.UpdateItemAsync(
            Channel,
            itemId,
            new("Renamed", null, null, null, null, "Wizard", null, null, null, null, null, null)
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        created.ErrorCode.Should().Be("VALIDATION_FAILED");
        changed.ErrorCode.Should().Be("VALIDATION_FAILED");
        CatalogItem row = await db.CatalogItems.SingleAsync();
        row.Permission.Should().Be("Vip");
        row.Name.Should().Be("Sound Alert");
    }

    [Fact]
    public async Task A_second_refund_fails_and_moves_no_money_and_no_stock()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, RecordingEventBus bus) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, stock: 5);
        long purchaseId = (await sut.PurchaseAsync(Channel, Buy(item))).Value.Id;

        Result<CatalogPurchaseDto> first = await sut.RefundPurchaseAsync(
            Channel,
            purchaseId,
            new("first", Buyer)
        );
        Result<CatalogPurchaseDto> second = await sut.RefundPurchaseAsync(
            Channel,
            purchaseId,
            new("second", Buyer)
        );
        Result<CatalogPurchaseDto> ofTheRefund = await sut.RefundPurchaseAsync(
            Channel,
            first.Value.Id,
            new("refund of a refund", Buyer)
        );

        second.ErrorCode.Should().Be("ALREADY_REFUNDED");
        second.ErrorMessage.Should().Be("This purchase is already refunded.");
        ofTheRefund.ErrorCode.Should().Be("ALREADY_REFUNDED");
        (await BalanceAsync(db)).Should().Be(100);
        (await sut.GetItemAsync(Channel, item)).Value.StockRemaining.Should().Be(5);
        db.CurrencyLedgerEntries.Count(e => e.EntryType == CurrencyEntryType.RefundCatalog)
            .Should()
            .Be(1);
        bus.Published.OfType<CatalogPurchaseRefundedEvent>().Should().ContainSingle();
        db.ChangeTracker.Clear();
        (await db.CatalogPurchases.SingleAsync(p => p.Id == purchaseId))
            .Status.Should()
            .Be(CatalogPurchaseStatus.Refunded);
    }

    [Fact]
    public async Task Two_purchases_of_one_item_are_each_refunded_once()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 30);
        long one = (await sut.PurchaseAsync(Channel, Buy(item))).Value.Id;
        long two = (await sut.PurchaseAsync(Channel, Buy(item))).Value.Id;

        Result<CatalogPurchaseDto> refundOne = await sut.RefundPurchaseAsync(
            Channel,
            one,
            new("sorry", Buyer)
        );
        Result<CatalogPurchaseDto> refundTwo = await sut.RefundPurchaseAsync(
            Channel,
            two,
            new("sorry", Buyer)
        );

        refundOne.IsSuccess.Should().BeTrue(refundOne.ErrorMessage);
        refundTwo.IsSuccess.Should().BeTrue(refundTwo.ErrorMessage);
        (await BalanceAsync(db)).Should().Be(100);
    }

    /// <summary>Before refunds marked the purchase itself, only the journal kept which purchase was refunded.</summary>
    [Fact]
    public async Task A_refund_recorded_only_in_the_journal_is_not_paid_again()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 30, stock: 5);
        long refundedBefore = (await sut.PurchaseAsync(Channel, Buy(item))).Value.Id;
        long stillPaid = (await sut.PurchaseAsync(Channel, Buy(item))).Value.Id;
        DateTime at = Clock.GetUtcNow().UtcDateTime;
        db.EventJournals.Add(
            new()
            {
                EventId = Guid.NewGuid(),
                BroadcasterId = Channel,
                StreamPosition = 9000,
                EventType = "CatalogPurchaseRefundedEvent",
                EventVersion = 1,
                Source = "domain",
                Payload = $$"""{"PurchaseId":{{refundedBefore}},"AmountRefunded":30}""",
                Metadata = "{}",
                OccurredAt = at,
                RecordedAt = at,
            }
        );
        await db.SaveChangesAsync();

        Result<CatalogPurchaseDto> again = await sut.RefundPurchaseAsync(
            Channel,
            refundedBefore,
            new("sorry", Buyer)
        );
        Result<CatalogPurchaseDto> other = await sut.RefundPurchaseAsync(
            Channel,
            stillPaid,
            new("sorry", Buyer)
        );

        again.ErrorCode.Should().Be("ALREADY_REFUNDED");
        other.IsSuccess.Should().BeTrue(other.ErrorMessage);
        (await BalanceAsync(db)).Should().Be(70); // 100 - 30 - 30 + 30
    }

    [Fact]
    public async Task A_retried_purchase_after_its_refund_is_not_charged_again()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (CatalogService sut, EventStoreTestDbContext db, _) = New(database);
        Guid item = await CreateAsync(sut, cost: 30);
        PurchaseRequest request = new(item, Buyer, null, 0, IdempotencyKey: "k2");
        long purchaseId = (await sut.PurchaseAsync(Channel, request)).Value.Id;
        await sut.RefundPurchaseAsync(Channel, purchaseId, new("sorry", Buyer));

        Result<CatalogPurchaseDto> retry = await sut.PurchaseAsync(Channel, request);

        retry.Value.Id.Should().Be(purchaseId);
        (await BalanceAsync(db)).Should().Be(100);
    }
}
