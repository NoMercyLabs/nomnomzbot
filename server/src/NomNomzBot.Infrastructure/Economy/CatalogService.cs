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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Store catalog + redemptions (economy.md §3.4). Items are CRUD; a purchase is idempotent per
/// <c>IdempotencyKey</c> (a retry returns the original, no second charge), enforces the
/// permission/cooldown/stock/per-stream guards, then debits through the ledger and records an immutable
/// purchase; a refund posts one reversing credit, marks the purchase refunded and adds a refund row.
/// </summary>
public sealed class CatalogService(
    IApplicationDbContext db,
    ICurrencyAccountService accounts,
    IEventBus eventBus,
    TimeProvider clock,
    // On first use: the invoker needs every step, and the steps that buy and refund need this service.
    Lazy<ICommandInvoker> invoker,
    IOutboundSanctionAccessor sanctions,
    ILogger<CatalogService> logger
) : ICatalogService
{
    /// <summary>The variable that names the purchase in a run a store item started.</summary>
    internal const string PurchaseVariable = "catalog.purchase.id";

    // Never change this value: it names the ledger's one refund credit per purchase.
    private static readonly Guid RefundNamespace = Guid.Parse(
        "6f0c2f5e-3b0a-4f0e-9a53-0b8f5b7f2d18"
    );

    public async Task<Result<PagedList<CatalogItemDto>>> ListItemsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<CatalogItem> query = db.CatalogItems.Where(i =>
            i.BroadcasterId == broadcasterId && i.DeletedAt == null
        );
        int total = await query.CountAsync(ct);
        List<CatalogItem> rows = await query
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Name)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<CatalogItemDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<CatalogItemDto>> GetItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    )
    {
        CatalogItem? item = await FindItemAsync(broadcasterId, itemId, ct);
        return (item is null) switch
        {
            true => Result.Failure<CatalogItemDto>("Item not found.", "NOT_FOUND"),
            false => Result.Success(ToDto(item)),
        };
    }

    public async Task<Result<CatalogItemDto>> CreateItemAsync(
        Guid broadcasterId,
        CreateCatalogItemRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Result.Failure<CatalogItemDto>("Name is required.", "VALIDATION_FAILED");
        if (string.IsNullOrWhiteSpace(request.SinkType))
            return Result.Failure<CatalogItemDto>("Sink type is required.", "VALIDATION_FAILED");
        if (request.Cost < 0)
            return Result.Failure<CatalogItemDto>("Cost cannot be negative.", "VALIDATION_FAILED");
        string permission = PermissionOrEveryone(request.Permission);
        if (PermissionLevelNames.ToLevelValue(permission) is null)
            return Errors
                .ValidationFailed(PermissionLevelNames.UnknownMessage(permission))
                .ToTyped<CatalogItemDto>();

        string normalized = request.Name.Trim().ToLowerInvariant();
        if (
            await db.CatalogItems.AnyAsync(
                i =>
                    i.BroadcasterId == broadcasterId
                    && i.NameNormalized == normalized
                    && i.DeletedAt == null,
                ct
            )
        )
            return Result.Failure<CatalogItemDto>(
                "An item with that name already exists.",
                "ALREADY_EXISTS"
            );

        Result pipelineOk = await db.EnsurePipelineInChannelAsync(
            broadcasterId,
            request.PipelineId,
            ct
        );
        if (pipelineOk.IsFailure)
            return pipelineOk.ToTyped<CatalogItemDto>();

        Result targetOk = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<CatalogItemDto>();

        CatalogItem item = new()
        {
            BroadcasterId = broadcasterId,
            Name = request.Name,
            NameNormalized = normalized,
            Description = request.Description,
            SinkType = request.SinkType,
            Cost = request.Cost,
            IconUrl = request.IconUrl,
            IsEnabled = request.IsEnabled,
            Permission = permission,
            PipelineId = request.PipelineId,
            CooldownSeconds = request.CooldownSeconds,
            CooldownPerUser = request.CooldownPerUser,
            StockLimit = request.StockLimit,
            StockRemaining = request.StockLimit,
            MaxPerViewerPerStream = request.MaxPerViewerPerStream,
            SortOrder = request.SortOrder,
        };
        BindingTargetBinder.ApplyTo(item, request.Target, item.PipelineId);
        db.CatalogItems.Add(item);
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, item.Id, "created", ct);
        return Result.Success(ToDto(item));
    }

    public async Task<Result<CatalogItemDto>> UpdateItemAsync(
        Guid broadcasterId,
        Guid itemId,
        UpdateCatalogItemRequest request,
        CancellationToken ct = default
    )
    {
        CatalogItem? item = await FindItemAsync(broadcasterId, itemId, ct);
        if (item is null)
            return Result.Failure<CatalogItemDto>("Item not found.", "NOT_FOUND");
        if (request.Cost is < 0)
            return Result.Failure<CatalogItemDto>("Cost cannot be negative.", "VALIDATION_FAILED");
        string permission = PermissionOrEveryone(request.Permission ?? item.Permission);
        if (request.Permission is not null && PermissionLevelNames.ToLevelValue(permission) is null)
            return Errors
                .ValidationFailed(PermissionLevelNames.UnknownMessage(permission))
                .ToTyped<CatalogItemDto>();

        if (request.Name is not null)
        {
            string normalized = request.Name.Trim().ToLowerInvariant();
            if (
                normalized != item.NameNormalized
                && await db.CatalogItems.AnyAsync(
                    i =>
                        i.BroadcasterId == broadcasterId
                        && i.NameNormalized == normalized
                        && i.Id != itemId
                        && i.DeletedAt == null,
                    ct
                )
            )
                return Result.Failure<CatalogItemDto>(
                    "An item with that name already exists.",
                    "ALREADY_EXISTS"
                );
            item.Name = request.Name;
            item.NameNormalized = normalized;
        }
        if (request.Description is not null)
            item.Description = request.Description;
        if (request.Cost is { } cost)
            item.Cost = cost;
        if (request.IconUrl is not null)
            item.IconUrl = request.IconUrl;
        if (request.IsEnabled is { } enabled)
            item.IsEnabled = enabled;
        if (request.Permission is not null)
            item.Permission = permission;
        if (request.PipelineId is not null)
        {
            Result pipelineOk = await db.EnsurePipelineInChannelAsync(
                broadcasterId,
                request.PipelineId,
                ct
            );
            if (pipelineOk.IsFailure)
                return pipelineOk.ToTyped<CatalogItemDto>();
            item.PipelineId = request.PipelineId;
        }
        Result targetOk = await BindingTargetBinder.ValidateAsync(
            db,
            broadcasterId,
            request.Target,
            ct
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<CatalogItemDto>();
        BindingTargetBinder.ApplyTo(item, request.Target, item.PipelineId);
        if (request.CooldownSeconds is { } cooldown)
            item.CooldownSeconds = cooldown;
        if (request.CooldownPerUser is { } perUser)
            item.CooldownPerUser = perUser;
        if (request.StockLimit is { } stock && stock != item.StockLimit)
        {
            // What was sold stays sold; an item that had no limit before starts with a full stock.
            int sold = item.StockLimit - item.StockRemaining ?? 0;
            item.StockRemaining = Math.Max(0, stock - sold);
            item.StockLimit = stock;
        }
        if (request.MaxPerViewerPerStream is { } maxPer)
            item.MaxPerViewerPerStream = maxPer;
        if (request.ClearStockLimit)
        {
            item.StockLimit = null;
            item.StockRemaining = null;
        }
        if (request.ClearMaxPerViewerPerStream)
            item.MaxPerViewerPerStream = null;
        if (request.SortOrder is { } sort)
            item.SortOrder = sort;

        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, item.Id, "updated", ct);
        return Result.Success(ToDto(item));
    }

    public async Task<Result> DeleteItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    )
    {
        CatalogItem? item = await FindItemAsync(broadcasterId, itemId, ct);
        if (item is null)
            return Result.Failure("Item not found.", "NOT_FOUND");
        item.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcasterId, item.Id, "deleted", ct);
        return Result.Success();
    }

    /// <summary>E5 dashboard live-sync: fired after every successful catalog-item write (not purchases/refunds,
    /// which are runtime ledger activity already covered by their own events).</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        Guid itemId,
        string action,
        CancellationToken ct
    ) =>
        eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "catalog",
                EntityId = itemId.ToString(),
                Action = action,
            },
            ct
        );

    public Task<Result<CatalogPurchaseDto>> PurchaseAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        CancellationToken ct = default
    ) => SellAsync(broadcasterId, request, paymentId: null, ct);

    public Task<Result<CatalogPurchaseDto>> PurchaseOnceAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        Guid paymentId,
        CancellationToken ct = default
    ) =>
        SellAsync(
            broadcasterId,
            request with
            {
                IdempotencyKey = paymentId.ToString(),
            },
            paymentId,
            ct
        );

    // With a payment id the ledger's unique index refuses the second of two calls at the same moment.
    private async Task<Result<CatalogPurchaseDto>> SellAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        Guid? paymentId,
        CancellationToken ct
    )
    {
        CatalogItem? item = await FindItemAsync(broadcasterId, request.ItemId, ct);
        if (item is null || !item.IsEnabled)
            return Result.Failure<CatalogPurchaseDto>("Item not available.", "NOT_FOUND");

        // Idempotency: a retried purchase (same key) is never charged again, refunded or not. The caller gets the
        // original, or a refusal when it asked for one payment only.
        if (await FindSoldAsync(broadcasterId, request.IdempotencyKey, ct) is { } prior)
            return AnswerRepeat(prior, paymentId);

        if (PermissionLevelNames.ToLevelValue(item.Permission) is not { } requiredLevel)
            return Result.Failure<CatalogPurchaseDto>(
                "This item has an unknown role under Who can buy. Pick the role again before anyone can buy it.",
                "FORBIDDEN"
            );
        if (request.RoleLevel < requiredLevel)
            return Result.Failure<CatalogPurchaseDto>(
                "Insufficient role to purchase this item.",
                "FORBIDDEN"
            );

        Result limits = await CheckLimitsAsync(item, request.BuyerUserId, ct);
        if (limits.IsFailure)
            return Result.Failure<CatalogPurchaseDto>(limits.ErrorMessage, limits.ErrorCode);

        Result<CatalogPurchase> sold = await accounts.InOneStepAsync(
            token => ChargeAndRecordAsync(item, request, paymentId, token),
            ct
        );
        if (sold.IsFailure)
            // Of two presses at once the second one ends here, with the purchase of the first.
            return await FindSoldAsync(broadcasterId, request.IdempotencyKey, ct) switch
            {
                { } first => AnswerRepeat(first, paymentId),
                null => Result.Failure<CatalogPurchaseDto>(sold.ErrorMessage, sold.ErrorCode),
            };

        CatalogPurchase purchase = sold.Value;
        if (item.StockLimit is not null)
            await SyncStockRemainingAsync(item.Id, ct);

        await eventBus.PublishAsync(
            new CatalogItemPurchasedEvent
            {
                BroadcasterId = broadcasterId,
                PurchaseId = purchase.Id,
                CatalogItemId = item.Id,
                BuyerUserId = request.BuyerUserId,
                BuyerAccountId = purchase.BuyerAccountId,
                CostPaid = item.Cost,
                SinkType = item.SinkType,
                PipelineId = item.PipelineId,
                Status = purchase.Status.ToString(),
            },
            ct
        );

        await RunDirectTargetAsync(broadcasterId, item, purchase, request, ct);
        return Result.Success(ToDto(purchase));
    }

    private static Result<CatalogPurchaseDto> AnswerRepeat(
        CatalogPurchase first,
        Guid? paymentId
    ) =>
        paymentId switch
        {
            null => Result.Success(ToDto(first)),
            _ => Result.Failure<CatalogPurchaseDto>("Already bought.", "ALREADY_RECORDED"),
        };

    private async Task<CatalogPurchase?> FindSoldAsync(
        Guid broadcasterId,
        string? idempotencyKey,
        CancellationToken ct
    ) =>
        string.IsNullOrEmpty(idempotencyKey) switch
        {
            true => null,
            false => await SoldPurchases(broadcasterId)
                .FirstOrDefaultAsync(purchase => purchase.IdempotencyKey == idempotencyKey, ct),
        };

    /// <summary>
    /// The debit, the stock and the purchase row, inside one points step. The debit comes first: it locks the
    /// ledger of the channel, so the checks after it see every purchase made before this one.
    /// </summary>
    private async Task<Result<CatalogPurchase>> ChargeAndRecordAsync(
        CatalogItem item,
        PurchaseRequest request,
        Guid? paymentId,
        CancellationToken ct
    )
    {
        Result<CurrencyLedgerEntryDto> debit = await accounts.PostLedgerEntryAsync(
            item.BroadcasterId,
            new(
                request.BuyerUserId,
                -item.Cost,
                nameof(CurrencyEntryType.SpendCatalog),
                nameof(CurrencyLedgerSourceType.CatalogItem),
                item.Id,
                EventId: paymentId,
                Reason: null,
                ActorUserId: null,
                IdempotencyKey: null,
                RefuseRepeat: paymentId is not null
            ),
            ct
        );
        if (debit.IsFailure)
            return Result.Failure<CatalogPurchase>(debit.ErrorMessage, debit.ErrorCode);

        if (await FindSoldAsync(item.BroadcasterId, request.IdempotencyKey, ct) is not null)
            return Result.Failure<CatalogPurchase>("Already bought.", "ALREADY_RECORDED");
        Result limits = await CheckLimitsAsync(item, request.BuyerUserId, ct);
        if (limits.IsFailure)
            return Result.Failure<CatalogPurchase>(limits.ErrorMessage, limits.ErrorCode);
        if (item.StockLimit is not null && !await TakeOneFromStockAsync(item.Id, ct))
            return Result.Failure<CatalogPurchase>("Item is out of stock.", "OUT_OF_STOCK");

        CatalogPurchase purchase = new()
        {
            BroadcasterId = item.BroadcasterId,
            CatalogItemId = item.Id,
            BuyerAccountId = debit.Value.AccountId,
            BuyerUserId = request.BuyerUserId,
            CostPaid = item.Cost,
            ItemNameSnapshot = item.Name,
            Status = CatalogPurchaseStatus.Completed,
            LedgerEntryId = debit.Value.Id,
            InputArgs = request.InputArgs,
            IdempotencyKey = request.IdempotencyKey,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.CatalogPurchases.Add(purchase);
        await db.SaveChangesAsync(ct);
        return Result.Success(purchase);
    }

    // The WHERE runs on the stored row at write time, so the last item goes to one buyer.
    private async Task<bool> TakeOneFromStockAsync(Guid itemId, CancellationToken ct) =>
        await db
            .CatalogItems.Where(i => i.Id == itemId && i.StockRemaining > 0)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.StockRemaining, i => i.StockRemaining - 1),
                ct
            ) > 0;

    /// <summary>The cooldown, the stock and the limit per stream of an item.</summary>
    private async Task<Result> CheckLimitsAsync(
        CatalogItem item,
        Guid buyerUserId,
        CancellationToken ct
    )
    {
        if (item.CooldownSeconds > 0)
        {
            DateTime cutoff = clock.GetUtcNow().UtcDateTime.AddSeconds(-item.CooldownSeconds);
            IQueryable<CatalogPurchase> recent = SoldPurchases(item.BroadcasterId)
                .Where(p => p.CatalogItemId == item.Id && p.CreatedAt > cutoff);
            if (item.CooldownPerUser)
                recent = recent.Where(p => p.BuyerUserId == buyerUserId);
            if (await recent.AnyAsync(ct))
                return Result.Failure("Item is on cooldown.", "ON_COOLDOWN");
        }

        if (item.StockLimit is not null && item.StockRemaining <= 0)
            return Result.Failure("Item is out of stock.", "OUT_OF_STOCK");

        if (item.MaxPerViewerPerStream is { } maxPerStream)
        {
            DateTime? streamStart = await EconomyStreamWindow.CurrentStreamStartAsync(
                db,
                item.BroadcasterId,
                ct
            );
            if (streamStart is { } since)
            {
                int already = await SoldPurchases(item.BroadcasterId)
                    .CountAsync(
                        p =>
                            p.CatalogItemId == item.Id
                            && p.BuyerUserId == buyerUserId
                            && p.CreatedAt >= since,
                        ct
                    );
                if (already >= maxPerStream)
                    return Result.Failure(
                        "Per-stream purchase limit reached for this item.",
                        "PER_STREAM_LIMIT"
                    );
            }
        }

        return Result.Success();
    }

    // A paid item runs its pipeline, command or action through the one invoker, with the buyer as the
    // invoker and the item data as variables. The buyer is already charged, so a fault is logged and never
    // unwinds the purchase. The streamer put the item in the store, so its flow runs on the channel's setup and
    // not on the buyer's rights.
    private async Task RunDirectTargetAsync(
        Guid broadcasterId,
        CatalogItem item,
        CatalogPurchase purchase,
        PurchaseRequest request,
        CancellationToken ct
    )
    {
        BindingTarget? target = item.GetBindingTarget();
        if (target is null)
            return;

        try
        {
            User? buyer = await db
                .Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == request.BuyerUserId, ct);
            using IDisposable sanction = sanctions.Begin(
                OutboundSanction.ChannelConfiguration($"catalog_item:{item.Id}")
            );
            Result<InvocationOutcome> run = await invoker.Value.InvokeAsync(
                broadcasterId,
                target,
                new(
                    buyer?.TwitchUserId ?? request.BuyerUserId.ToString(),
                    buyer?.DisplayName,
                    request.InputArgs ?? string.Empty,
                    "catalog",
                    Variables: new Dictionary<string, string>
                    {
                        ["catalog.item.id"] = item.Id.ToString(),
                        ["catalog.item.name"] = item.Name,
                        ["catalog.item.cost"] = item.Cost.ToString(CultureInfo.InvariantCulture),
                        [PurchaseVariable] = purchase.Id.ToString(CultureInfo.InvariantCulture),
                    }
                ),
                ct
            );
            if (run.IsFailure || !run.Value.Succeeded)
                logger.LogWarning(
                    "Catalog item {ItemId} purchase {PurchaseId} could not run its {Kind} target: {Error}",
                    item.Id,
                    purchase.Id,
                    target.Kind,
                    run.IsFailure ? run.ErrorMessage : run.Value.Error
                );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Catalog item {ItemId} purchase {PurchaseId} {Kind} target failed",
                item.Id,
                purchase.Id,
                target.Kind
            );
        }
    }

    public async Task<Result<CatalogPurchaseDto>> RefundPurchaseAsync(
        Guid broadcasterId,
        long purchaseId,
        RefundRequest request,
        CancellationToken ct = default
    )
    {
        CatalogPurchase? original = await db.CatalogPurchases.FirstOrDefaultAsync(
            p =>
                p.BroadcasterId == broadcasterId
                && p.Id == purchaseId
                && (
                    p.Status == CatalogPurchaseStatus.Completed
                    || p.Status == CatalogPurchaseStatus.Refunded
                ),
            ct
        );
        if (original is null)
            return Result.Failure<CatalogPurchaseDto>("Completed purchase not found.", "NOT_FOUND");
        if (
            original.Status == CatalogPurchaseStatus.Refunded
            || await IsRefundInJournalAsync(original, ct)
        )
            return AlreadyRefunded();

        // The EventId is the same on every try, so the ledger's unique index pays one credit per purchase, also
        // when a refund stopped halfway and is sent again.
        Result<CurrencyLedgerEntryDto> credit = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                original.BuyerUserId,
                original.CostPaid,
                nameof(CurrencyEntryType.RefundCatalog),
                nameof(CurrencyLedgerSourceType.CatalogItem),
                original.CatalogItemId,
                NameBasedGuid.Version5(RefundNamespace, $"{broadcasterId:N}:{original.Id}"),
                request.Reason,
                request.ActorUserId,
                IdempotencyKey: null
            ),
            ct
        );
        if (credit.IsFailure)
            return Result.Failure<CatalogPurchaseDto>(credit.ErrorMessage, credit.ErrorCode);

        CatalogPurchase refundRow = new()
        {
            BroadcasterId = broadcasterId,
            CatalogItemId = original.CatalogItemId,
            BuyerAccountId = original.BuyerAccountId,
            BuyerUserId = original.BuyerUserId,
            CostPaid = original.CostPaid,
            ItemNameSnapshot = original.ItemNameSnapshot,
            Status = CatalogPurchaseStatus.Refunded,
            LedgerEntryId = credit.Value.Id,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        if (!await CloseRefundAsync(original, refundRow, ct))
            return AlreadyRefunded();
        await SyncStockRemainingAsync(original.CatalogItemId, ct);

        await eventBus.PublishAsync(
            new CatalogPurchaseRefundedEvent
            {
                BroadcasterId = broadcasterId,
                PurchaseId = original.Id,
                CatalogItemId = original.CatalogItemId,
                BuyerUserId = original.BuyerUserId,
                AmountRefunded = original.CostPaid,
                ReversalLedgerEntryId = credit.Value.Id,
            },
            ct
        );
        return Result.Success(ToDto(refundRow));
    }

    /// <summary>
    /// Marks the purchase refunded, gives one back to the stock and adds the refund row, in one transaction. The
    /// WHERE on Completed runs at write time, so of two refunds at once only one gets true.
    /// </summary>
    private async Task<bool> CloseRefundAsync(
        CatalogPurchase original,
        CatalogPurchase refundRow,
        CancellationToken ct
    )
    {
        DbContext context = RequireDbContext();
        db.CatalogPurchases.Add(refundRow);
        bool closed = await context.ExecuteInTransactionAsync(
            async token =>
            {
                int marked = await db
                    .CatalogPurchases.Where(p =>
                        p.Id == original.Id && p.Status == CatalogPurchaseStatus.Completed
                    )
                    .ExecuteUpdateAsync(
                        setters =>
                            setters.SetProperty(p => p.Status, CatalogPurchaseStatus.Refunded),
                        token
                    );
                if (marked == 0)
                    return false;

                // Only an item with a stock limit has a StockRemaining to give back to.
                await db
                    .CatalogItems.Where(i => i.Id == original.CatalogItemId && i.StockLimit != null)
                    .ExecuteUpdateAsync(
                        setters =>
                            setters.SetProperty(i => i.StockRemaining, i => i.StockRemaining + 1),
                        token
                    );
                // The row stays Added until the commit, so a retried attempt inserts it again.
                await context.SaveChangesAsync(acceptAllChangesOnSuccess: false, token);
                return true;
            },
            ct,
            shouldCommit: won => won
        );
        if (!closed)
        {
            context.Entry(refundRow).State = EntityState.Detached;
            return false;
        }

        context.ChangeTracker.AcceptAllChanges();
        original.Status = CatalogPurchaseStatus.Refunded;
        SyncWithoutPersisting(context.Entry(original).Property(p => p.Status), original.Status);
        return true;
    }

    /// <summary>
    /// ExecuteUpdateAsync bypasses the change tracker, so an item this context already loaded would keep its old
    /// StockRemaining. This reads the saved value into it.
    /// </summary>
    private async Task SyncStockRemainingAsync(Guid itemId, CancellationToken ct)
    {
        CatalogItem? tracked = db.CatalogItems.Local.FirstOrDefault(i => i.Id == itemId);
        if (tracked is null)
            return;
        tracked.StockRemaining = await db
            .CatalogItems.AsNoTracking()
            .Where(i => i.Id == itemId)
            .Select(i => i.StockRemaining)
            .FirstOrDefaultAsync(ct);
        SyncWithoutPersisting(
            RequireDbContext().Entry(tracked).Property(i => i.StockRemaining),
            tracked.StockRemaining
        );
    }

    /// <summary>
    /// Refunds made before a refund marked its purchase left only their event as proof of which purchase it was.
    /// </summary>
    private async Task<bool> IsRefundInJournalAsync(CatalogPurchase purchase, CancellationToken ct)
    {
        List<string> payloads = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == purchase.BroadcasterId
                && e.EventType == nameof(CatalogPurchaseRefundedEvent)
                && e.OccurredAt >= purchase.CreatedAt
                && !e.PayloadIsEncrypted
            )
            .Select(e => e.Payload)
            .ToListAsync(ct);
        return payloads.Any(payload =>
            ViewerResolver
                .TryParse(payload)
                ?.Value<long?>(nameof(CatalogPurchaseRefundedEvent.PurchaseId)) == purchase.Id
        );
    }

    private static Result<CatalogPurchaseDto> AlreadyRefunded() =>
        Result.Failure<CatalogPurchaseDto>(
            "This purchase is already refunded.",
            "ALREADY_REFUNDED"
        );

    /// <summary>
    /// What was sold, refunded or not: a refunded purchase still counts toward the cooldown and the limit per
    /// stream. A refund row is not a sale; its ledger entry is the credit.
    /// </summary>
    private IQueryable<CatalogPurchase> SoldPurchases(Guid broadcasterId) =>
        db.CatalogPurchases.Where(p =>
            p.BroadcasterId == broadcasterId
            && (
                p.Status == CatalogPurchaseStatus.Completed
                || (
                    p.Status == CatalogPurchaseStatus.Refunded
                    && db.CurrencyLedgerEntries.Any(e =>
                        e.Id == p.LedgerEntryId && e.EntryType == CurrencyEntryType.SpendCatalog
                    )
                )
            )
        );

    private DbContext RequireDbContext() =>
        db as DbContext
        ?? throw new InvalidOperationException(
            "CatalogService requires a relational DbContext-backed IApplicationDbContext."
        );

    private static string PermissionOrEveryone(string? permission) =>
        string.IsNullOrWhiteSpace(permission) switch
        {
            true => nameof(PermissionLevel.Everyone),
            false => permission,
        };

    public async Task<Result<PagedList<CatalogPurchaseDto>>> ListPurchasesAsync(
        Guid broadcasterId,
        PurchaseFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<CatalogPurchase> query = db.CatalogPurchases.Where(p =>
            p.BroadcasterId == broadcasterId
        );
        if (filter.CatalogItemId is { } itemId)
            query = query.Where(p => p.CatalogItemId == itemId);
        if (filter.BuyerUserId is { } buyer)
            query = query.Where(p => p.BuyerUserId == buyer);
        if (
            filter.Status is not null
            && Enum.TryParse(filter.Status, ignoreCase: true, out CatalogPurchaseStatus status)
        )
            query = query.Where(p => p.Status == status);

        int total = await query.CountAsync(ct);
        List<CatalogPurchase> rows = await query
            .OrderByDescending(p => p.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<CatalogPurchaseDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    /// <summary>
    /// Accepts a property's already-assigned CurrentValue as the new baseline WITHOUT letting a later
    /// SaveChangesAsync in this unit of work re-persist it. See
    /// <c>CurrencyAccountService.SyncWithoutPersisting</c> (S004) for why setting only OriginalValue is
    /// not sufficient — IsModified must be explicitly cleared AFTER OriginalValue already equals
    /// CurrentValue.
    /// </summary>
    private static void SyncWithoutPersisting<TEntity, TValue>(
        PropertyEntry<TEntity, TValue> property,
        TValue currentValue
    )
        where TEntity : class
    {
        property.OriginalValue = currentValue;
        property.IsModified = false;
    }

    private Task<CatalogItem?> FindItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct
    ) =>
        db.CatalogItems.FirstOrDefaultAsync(
            i => i.BroadcasterId == broadcasterId && i.Id == itemId && i.DeletedAt == null,
            ct
        );

    private static CatalogItemDto ToDto(CatalogItem i) =>
        new(
            i.Id,
            i.Name,
            i.Description,
            i.SinkType,
            i.Cost,
            i.IconUrl,
            i.IsEnabled,
            i.Permission,
            i.PipelineId,
            i.GetBindingTarget(),
            i.CooldownSeconds,
            i.CooldownPerUser,
            i.StockLimit,
            i.StockRemaining,
            i.MaxPerViewerPerStream,
            i.SortOrder,
            i.CreatedAt,
            i.UpdatedAt
        );

    private static CatalogPurchaseDto ToDto(CatalogPurchase p) =>
        new(
            p.Id,
            p.CatalogItemId,
            p.BuyerUserId,
            p.BuyerAccountId,
            p.CostPaid,
            p.ItemNameSnapshot,
            p.Status.ToString(),
            p.LedgerEntryId,
            p.InputArgs,
            p.CreatedAt
        );

    /// <summary>Counts the purchase history that would lose its catalog item. FK-backed, so exhaustive.</summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteItemBlastRadiusAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    )
    {
        bool exists = await db.CatalogItems.AnyAsync(
            item => item.BroadcasterId == broadcasterId && item.Id == itemId,
            ct
        );
        if (!exists)
            return Result<BlastRadiusDto>.Failure(
                $"Catalog item '{itemId}' was not found.",
                "NOT_FOUND"
            );

        int purchases = await db.CatalogPurchases.CountAsync(
            purchase => purchase.BroadcasterId == broadcasterId && purchase.CatalogItemId == itemId,
            ct
        );

        List<BlastRadiusCategoryDto> categories = [];
        if (purchases > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.CatalogPurchases, purchases, [])
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, IsMinimum: false));
    }
}
