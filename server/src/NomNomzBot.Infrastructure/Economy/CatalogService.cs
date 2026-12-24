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
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Store catalog + redemptions (economy.md §3.4). Items are CRUD; a purchase is idempotent per
/// <c>IdempotencyKey</c> (a retry returns the original, no second charge), enforces the
/// permission/cooldown/stock/per-stream guards, then debits through the ledger and records an immutable
/// purchase; a refund posts a reversing credit and an append-only refunded row. (Deferred — documented: the
/// PipelineId-exists check is left to the caller, and the reversing entry's RelatedEntryId link awaits a
/// ledger-command field. The purchase debit is atomic on its own; the purchase row is written immediately after.)
/// </summary>
public sealed class CatalogService(
    IApplicationDbContext db,
    ICurrencyAccountService accounts,
    IEventBus eventBus,
    TimeProvider clock,
    ICommandInvoker invoker,
    IOutboundSanctionAccessor sanctions,
    ILogger<CatalogService> logger
) : ICatalogService
{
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
            Permission = string.IsNullOrWhiteSpace(request.Permission) switch
            {
                true => nameof(CommunityStanding.Everyone),
                false => request.Permission,
            },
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
            item.Permission = request.Permission;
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

    public async Task<Result<CatalogPurchaseDto>> PurchaseAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        CancellationToken ct = default
    )
    {
        CatalogItem? item = await FindItemAsync(broadcasterId, request.ItemId, ct);
        if (item is null || !item.IsEnabled)
            return Result.Failure<CatalogPurchaseDto>("Item not available.", "NOT_FOUND");

        // Idempotency: a retried purchase (same key) returns the original — no second charge.
        if (!string.IsNullOrEmpty(request.IdempotencyKey))
        {
            CatalogPurchase? prior = await db.CatalogPurchases.FirstOrDefaultAsync(
                p =>
                    p.BroadcasterId == broadcasterId
                    && p.IdempotencyKey == request.IdempotencyKey
                    && p.Status == CatalogPurchaseStatus.Completed,
                ct
            );
            if (prior is not null)
                return Result.Success(ToDto(prior));
        }

        int requiredLevel = Enum.TryParse(
            item.Permission,
            ignoreCase: true,
            out CommunityStanding standing
        ) switch
        {
            true => standing.ToLevel(),
            false => 0,
        };
        if (request.RoleLevel < requiredLevel)
            return Result.Failure<CatalogPurchaseDto>(
                "Insufficient role to purchase this item.",
                "FORBIDDEN"
            );

        if (item.CooldownSeconds > 0)
        {
            DateTime cutoff = clock.GetUtcNow().UtcDateTime.AddSeconds(-item.CooldownSeconds);
            IQueryable<CatalogPurchase> recent = db.CatalogPurchases.Where(p =>
                p.BroadcasterId == broadcasterId
                && p.CatalogItemId == item.Id
                && p.Status == CatalogPurchaseStatus.Completed
                && p.CreatedAt > cutoff
            );
            if (item.CooldownPerUser)
                recent = recent.Where(p => p.BuyerUserId == request.BuyerUserId);
            if (await recent.AnyAsync(ct))
                return Result.Failure<CatalogPurchaseDto>("Item is on cooldown.", "ON_COOLDOWN");
        }

        if (item.StockLimit is not null && item.StockRemaining <= 0)
            return Result.Failure<CatalogPurchaseDto>("Item is out of stock.", "OUT_OF_STOCK");

        if (item.MaxPerViewerPerStream is { } maxPerStream)
        {
            DateTime? streamStart = await EconomyStreamWindow.CurrentStreamStartAsync(
                db,
                broadcasterId,
                ct
            );
            if (streamStart is { } since)
            {
                int already = await db.CatalogPurchases.CountAsync(
                    p =>
                        p.BroadcasterId == broadcasterId
                        && p.CatalogItemId == item.Id
                        && p.BuyerUserId == request.BuyerUserId
                        && p.Status == CatalogPurchaseStatus.Completed
                        && p.CreatedAt >= since,
                    ct
                );
                if (already >= maxPerStream)
                    return Result.Failure<CatalogPurchaseDto>(
                        "Per-stream purchase limit reached for this item.",
                        "PER_STREAM_LIMIT"
                    );
            }
        }

        // Atomically reserve one unit of stock BEFORE charging: the WHERE predicate is evaluated against
        // the CURRENT row at write time (not the `item.StockRemaining` read above), so two concurrent
        // purchases of the last unit cannot both pass — only one UPDATE can match `StockRemaining > 0`
        // when there is exactly one unit left. Mirrors S004's ExecuteUpdateAsync-with-guard mechanism
        // (CurrencyAccountService.AppendAsync) rather than the prior in-memory read-modify-write.
        bool hasStockLimit = item.StockLimit is not null;
        Guid catalogItemId = item.Id;
        if (hasStockLimit)
        {
            int reservedRows = await db
                .CatalogItems.Where(i => i.Id == catalogItemId && i.StockRemaining > 0)
                .ExecuteUpdateAsync(
                    setters =>
                        setters.SetProperty(i => i.StockRemaining, i => i.StockRemaining - 1),
                    ct
                );
            if (reservedRows == 0)
                return Result.Failure<CatalogPurchaseDto>("Item is out of stock.", "OUT_OF_STOCK");

            // ExecuteUpdateAsync bypasses the change tracker, so the tracked `item` instance loaded above
            // would otherwise keep serving its stale pre-reservation StockRemaining to any other code in
            // this unit of work that looks it up again (EF's identity map always prefers the tracked
            // instance). Sync the CLR value in place and re-baseline its ORIGINAL value so a later
            // SaveChangesAsync in this same request does not re-persist a stale value over the reservation
            // — mirrors CurrencyAccountService.SyncWithoutPersisting (S004).
            item.StockRemaining -= 1;
            if (db is DbContext dbContext)
                SyncWithoutPersisting(
                    dbContext.Entry(item).Property(i => i.StockRemaining),
                    item.StockRemaining
                );
        }

        Result<CurrencyLedgerEntryDto> debit = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                request.BuyerUserId,
                -item.Cost,
                nameof(CurrencyEntryType.SpendCatalog),
                nameof(CurrencyLedgerSourceType.CatalogItem),
                item.Id,
                EventId: null,
                Reason: null,
                ActorUserId: null,
                IdempotencyKey: null
            ),
            ct
        );
        if (debit.IsFailure)
        {
            // Compensate the reservation: the debit that would have consumed it never happened.
            if (hasStockLimit)
            {
                await db
                    .CatalogItems.Where(i => i.Id == catalogItemId)
                    .ExecuteUpdateAsync(
                        setters =>
                            setters.SetProperty(i => i.StockRemaining, i => i.StockRemaining + 1),
                        ct
                    );
                item.StockRemaining += 1;
                if (db is DbContext dbContext)
                    SyncWithoutPersisting(
                        dbContext.Entry(item).Property(i => i.StockRemaining),
                        item.StockRemaining
                    );
            }
            return Result.Failure<CatalogPurchaseDto>(debit.ErrorMessage, debit.ErrorCode);
        }

        CatalogPurchase purchase = new()
        {
            BroadcasterId = broadcasterId,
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

        await eventBus.PublishAsync(
            new CatalogItemPurchasedEvent
            {
                BroadcasterId = broadcasterId,
                PurchaseId = purchase.Id,
                CatalogItemId = item.Id,
                BuyerUserId = request.BuyerUserId,
                BuyerAccountId = debit.Value.AccountId,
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
            Result<InvocationOutcome> run = await invoker.InvokeAsync(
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
                        ["catalog.purchase.id"] = purchase.Id.ToString(
                            CultureInfo.InvariantCulture
                        ),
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
                && p.Status == CatalogPurchaseStatus.Completed,
            ct
        );
        if (original is null)
            return Result.Failure<CatalogPurchaseDto>("Completed purchase not found.", "NOT_FOUND");

        Result<CurrencyLedgerEntryDto> credit = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                original.BuyerUserId,
                original.CostPaid,
                nameof(CurrencyEntryType.RefundCatalog),
                nameof(CurrencyLedgerSourceType.CatalogItem),
                original.CatalogItemId,
                EventId: null,
                request.Reason,
                request.ActorUserId,
                IdempotencyKey: null
            ),
            ct
        );
        if (credit.IsFailure)
            return Result.Failure<CatalogPurchaseDto>(credit.ErrorMessage, credit.ErrorCode);

        // Atomic restock — SET StockRemaining = StockRemaining + 1 evaluated at write time, not a prior
        // in-memory read, so a refund racing a concurrent purchase's atomic reservation cannot lose the
        // other side's update. Only items WITH a stock limit carry a StockRemaining to restock.
        int restockedRows = await db
            .CatalogItems.Where(i => i.Id == original.CatalogItemId && i.StockLimit != null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.StockRemaining, i => i.StockRemaining + 1),
                ct
            );
        if (restockedRows > 0)
        {
            // ExecuteUpdateAsync bypasses the change tracker — if this DbContext already has the item
            // loaded (e.g. a prior GetItemAsync in the same unit of work), its identity-map instance would
            // otherwise keep serving the pre-restock StockRemaining. Sync it in place; see
            // CurrencyAccountService.SyncWithoutPersisting (S004).
            CatalogItem? trackedItem = await db.CatalogItems.FirstOrDefaultAsync(
                i => i.Id == original.CatalogItemId,
                ct
            );
            if (trackedItem is not null && db is DbContext dbContext)
            {
                trackedItem.StockRemaining = (
                    await db
                        .CatalogItems.AsNoTracking()
                        .Where(i => i.Id == original.CatalogItemId)
                        .Select(i => i.StockRemaining)
                        .FirstAsync(ct)
                );
                SyncWithoutPersisting(
                    dbContext.Entry(trackedItem).Property(i => i.StockRemaining),
                    trackedItem.StockRemaining
                );
            }
        }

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
        db.CatalogPurchases.Add(refundRow);
        await db.SaveChangesAsync(ct);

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
    private static void SyncWithoutPersisting<TValue>(
        PropertyEntry<CatalogItem, TValue> property,
        TValue currentValue
    )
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
