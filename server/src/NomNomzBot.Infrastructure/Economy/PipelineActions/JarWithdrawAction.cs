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
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>Takes points out of a savings jar and gives them to one named viewer, once per trigger.</summary>
public sealed class JarWithdrawAction(
    ISavingsJarService jars,
    IPipelinePersonService people,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    public string ActionType => "jar_withdraw";

    public IReadOnlyList<string> OutputVariables => ["jar.balance"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.jar_withdraw.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "jar_id",
                PipelineActionFieldKind.SavingsJar,
                Required: true,
                Description: new("pipeline.jar_withdraw.jar_id.help")
            ),
            WalletStep.Viewer("user_id", new("pipeline.jar_withdraw.user_id.help")),
            WalletStep.Amount(new("pipeline.jar_withdraw.amount.help")),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!OwnedIdCodec.TryDecode(action.GetString("jar_id"), out Guid jarId))
            return ActionResult.Failure($"{ActionType}: pick a savings jar", "VALIDATION_FAILED");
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

        Result<JarMovementDto> taken = await jars.WithdrawOnceAsync(
            await WalletStep.ChannelAsync(db, ctx),
            new(jarId, holder.Value.UserId, amount, await WalletStep.OwnerAsync(db, ctx)),
            WalletStep.PaymentId(ctx, holder.Value.UserId),
            ctx.CancellationToken
        );
        if (taken.IsFailure)
            return WalletStep.Refused(ActionType, taken);

        string left = taken.Value.JarBalanceAfter.ToString(CultureInfo.InvariantCulture);
        ctx.Variables["jar.balance"] = left;
        return ActionResult.Success(left);
    }
}
