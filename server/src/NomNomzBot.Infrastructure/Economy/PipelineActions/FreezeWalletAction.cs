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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>Freezes the points of one named viewer, so nothing is earned or spent, or unfreezes them.</summary>
public sealed class FreezeWalletAction(
    ICurrencyAccountService accounts,
    IPipelinePersonService people,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    private const string Freeze = "freeze";
    private const string Unfreeze = "unfreeze";

    public string ActionType => "freeze_wallet";

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.freeze_wallet.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            WalletStep.Viewer("user_id", new("pipeline.freeze_wallet.user_id.help")),
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Freeze, Unfreeze],
                Description: new("pipeline.freeze_wallet.state.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? state = action.GetString("state");
        if (state is not (Freeze or Unfreeze))
            return ActionResult.Failure(
                $"{ActionType}: choose freeze or unfreeze",
                "VALIDATION_FAILED"
            );

        Result<WalletHolder> holder = await WalletStep.FindHolderAsync(
            people,
            users,
            ctx,
            action.GetString("user_id")
        );
        if (holder.IsFailure)
            return WalletStep.Refused(ActionType, holder);

        Result<CurrencyAccountDto> changed = await accounts.SetFrozenAsync(
            await WalletStep.ChannelAsync(db, ctx),
            holder.Value.UserId,
            state == Freeze,
            ctx.CancellationToken
        );
        if (changed.IsFailure)
            return WalletStep.Refused(ActionType, changed);

        return ActionResult.Success($"{state}: {holder.Value.DisplayName}");
    }
}
