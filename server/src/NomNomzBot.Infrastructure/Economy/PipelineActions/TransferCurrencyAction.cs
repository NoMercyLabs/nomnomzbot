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

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>Moves points from one named viewer to another, once per trigger.</summary>
public sealed class TransferCurrencyAction(
    ICurrencyAccountService accounts,
    IPipelinePersonService people,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    public string ActionType => "transfer_currency";

    public IReadOnlyList<string> OutputVariables => ["balance.from", "balance.to"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.transfer_currency.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            WalletStep.Viewer("from_user_id", new("pipeline.transfer_currency.from_user_id.help")),
            WalletStep.Viewer("to_user_id", new("pipeline.transfer_currency.to_user_id.help")),
            WalletStep.Amount(new("pipeline.transfer_currency.amount.help")),
            WalletStep.Reason(new("pipeline.transfer_currency.reason.help")),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (WalletStep.PositiveNumber(action, WalletStep.AmountField) is not { } amount)
            return WalletStep.NoAmount(ActionType);

        Result<WalletHolder> from = await WalletStep.FindHolderAsync(
            people,
            users,
            ctx,
            action.GetString("from_user_id")
        );
        if (from.IsFailure)
            return WalletStep.Refused(ActionType, from);
        Result<WalletHolder> to = await WalletStep.FindHolderAsync(
            people,
            users,
            ctx,
            action.GetString("to_user_id")
        );
        if (to.IsFailure)
            return WalletStep.Refused(ActionType, to);

        Result<TransferResultDto> moved = await accounts.TransferOnceAsync(
            await WalletStep.ChannelAsync(db, ctx),
            new(
                from.Value.UserId,
                to.Value.UserId,
                amount,
                action.GetString("reason"),
                await WalletStep.OwnerAsync(db, ctx)
            ),
            WalletStep.PaymentId(ctx, to.Value.UserId),
            ctx.CancellationToken
        );
        if (moved.IsFailure)
            return WalletStep.Refused(ActionType, moved);

        ctx.Variables["balance.from"] = moved.Value.Debit.BalanceAfter.ToString(
            CultureInfo.InvariantCulture
        );
        ctx.Variables["balance.to"] = moved.Value.Credit.BalanceAfter.ToString(
            CultureInfo.InvariantCulture
        );
        return ActionResult.Success(
            $"moved {amount} from {from.Value.DisplayName} to {to.Value.DisplayName}"
        );
    }
}
