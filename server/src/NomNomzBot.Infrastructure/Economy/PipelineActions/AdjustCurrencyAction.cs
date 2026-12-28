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
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Economy.Enums;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>Gives points to one named viewer or takes them, as the Balances tab does, once per trigger.</summary>
public sealed class AdjustCurrencyAction(
    ICurrencyAccountService accounts,
    IPipelinePersonService people,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    private const string Give = "give";
    private const string Take = "take";

    public string ActionType => "adjust_currency";

    public IReadOnlyList<string> OutputVariables => ["balance"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.adjust_currency.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            WalletStep.Viewer("user_id", new("pipeline.adjust_currency.user_id.help")),
            new(
                "direction",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Give, Take],
                Description: new("pipeline.adjust_currency.direction.help")
            ),
            WalletStep.Amount(new("pipeline.adjust_currency.amount.help")),
            WalletStep.Reason(new("pipeline.adjust_currency.reason.help")),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? direction = action.GetString("direction");
        if (direction is not (Give or Take))
            return ActionResult.Failure($"{ActionType}: choose give or take", "VALIDATION_FAILED");
        if (WalletStep.PositiveNumber(action, WalletStep.AmountField) is not { } amount)
            return WalletStep.NoAmount(ActionType);

        Result<WalletHolder> holder = await WalletStep.FindHolderAsync(
            people,
            users,
            ctx,
            action.GetString("user_id")
        );
        if (holder.IsFailure)
            return WalletStep.Refused(ActionType, holder);

        Result<CurrencyLedgerEntryDto> moved = await accounts.PostLedgerEntryAsync(
            await WalletStep.ChannelAsync(db, ctx),
            new(
                holder.Value.UserId,
                direction == Give ? amount : -amount,
                nameof(CurrencyEntryType.AdminAdjust),
                nameof(CurrencyLedgerSourceType.Pipeline),
                SourceId: null,
                WalletStep.PaymentId(ctx, holder.Value.UserId),
                action.GetString("reason"),
                await WalletStep.OwnerAsync(db, ctx),
                IdempotencyKey: null,
                RefuseRepeat: true
            ),
            ctx.CancellationToken
        );
        if (moved.IsFailure)
            return WalletStep.Refused(ActionType, moved);

        string balance = moved.Value.BalanceAfter.ToString(CultureInfo.InvariantCulture);
        ctx.Variables["balance"] = balance;
        return ActionResult.Success(balance);
    }
}
