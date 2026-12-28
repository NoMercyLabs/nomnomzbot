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
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>
/// Gives the points of one store purchase back. Without a number it is the purchase that started the run, never
/// "the last one": that would refund an older purchase when the trigger comes twice.
/// </summary>
public sealed class RefundPurchaseAction(ICatalogService catalog, IApplicationDbContext db)
    : ICommandAction
{
    private const string PurchaseField = "purchase_id";
    private const string PurchaseVariable = "catalog.purchase.id";

    public string ActionType => "refund_purchase";

    public IReadOnlyList<string> OutputVariables => ["refund.amount", "refund.item"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.refund_purchase.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                PurchaseField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.refund_purchase.purchase_id.help")
            ),
            WalletStep.Reason(new("pipeline.refund_purchase.reason.help")),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? typed = action.GetString(PurchaseField);
        string? purchase = string.IsNullOrWhiteSpace(typed) switch
        {
            true => ctx.Variables.GetValueOrDefault(PurchaseVariable),
            false => typed.Trim(),
        };
        if (
            !long.TryParse(
                purchase,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long purchaseId
            )
        )
            return ActionResult.Failure(
                $"{ActionType}: no purchase was named. Start the pipeline from a store item, or fill in the purchase number",
                "VALIDATION_FAILED"
            );

        Result<CatalogPurchaseDto> refunded = await catalog.RefundPurchaseAsync(
            ctx.BroadcasterId,
            purchaseId,
            new(action.GetString("reason") ?? string.Empty, await WalletStep.OwnerAsync(db, ctx)),
            ctx.CancellationToken
        );
        if (refunded.IsFailure)
            return WalletStep.Refused(ActionType, refunded);

        ctx.Variables["refund.amount"] = refunded.Value.CostPaid.ToString(
            CultureInfo.InvariantCulture
        );
        ctx.Variables["refund.item"] = refunded.Value.ItemNameSnapshot;
        return ActionResult.Success($"refunded {refunded.Value.ItemNameSnapshot}");
    }
}
