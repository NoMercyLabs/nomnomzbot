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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>
/// Buys a store item for the viewer who started the run, once per trigger. There is no field for another viewer:
/// a typed name would let one viewer spend the points of another.
/// </summary>
public sealed class PurchaseItemAction(
    ICatalogService catalog,
    IRoleResolver roles,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    private const string ItemField = "item_id";
    private const string InputField = "input_args";

    public string ActionType => "purchase_item";

    public IReadOnlyList<string> OutputVariables =>
        ["purchase.id", "purchase.item", "purchase.cost"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.purchase_item.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                ItemField,
                PipelineActionFieldKind.StoreItem,
                Required: true,
                Description: new("pipeline.purchase_item.item_id.help")
            ),
            new(
                InputField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.purchase_item.input_args.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        // An item that buys an item is a new trigger each time, so once per trigger would not stop that loop.
        if (ctx.Variables.ContainsKey(CatalogService.PurchaseVariable))
            return ActionResult.Failure(
                $"{ActionType}: a store purchase started this pipeline, so it cannot buy another item",
                "VALIDATION_FAILED"
            );
        if (!OwnedIdCodec.TryDecode(action.GetString(ItemField), out Guid itemId))
            return ActionResult.Failure($"{ActionType}: pick a store item", "VALIDATION_FAILED");

        Result<Guid> buyer = await users.ResolveTriggeringUserIdAsync(ctx, ActionType);
        if (buyer.IsFailure)
            return ActionResult.Failure(
                buyer.ErrorMessage ?? $"{ActionType}: the viewer could not be resolved",
                buyer.ErrorCode
            );
        Result<int> level = await roles.ResolveEffectiveLevelAsync(
            buyer.Value,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (level.IsFailure)
            return WalletStep.Refused(ActionType, level);

        string? input = action.GetString(InputField);
        Result<CatalogPurchaseDto> bought = await catalog.PurchaseOnceAsync(
            await WalletStep.ChannelAsync(db, ctx),
            new(
                itemId,
                buyer.Value,
                string.IsNullOrWhiteSpace(input) ? null : input,
                level.Value,
                IdempotencyKey: null
            ),
            WalletStep.PaymentId(ctx, buyer.Value),
            ctx.CancellationToken
        );
        if (bought.IsFailure)
            return WalletStep.Refused(ActionType, bought);

        CatalogPurchaseDto purchase = bought.Value;
        ctx.Variables["purchase.id"] = purchase.Id.ToString(CultureInfo.InvariantCulture);
        ctx.Variables["purchase.item"] = purchase.ItemNameSnapshot;
        ctx.Variables["purchase.cost"] = purchase.CostPaid.ToString(CultureInfo.InvariantCulture);
        return ActionResult.Success($"bought {purchase.ItemNameSnapshot}");
    }
}
