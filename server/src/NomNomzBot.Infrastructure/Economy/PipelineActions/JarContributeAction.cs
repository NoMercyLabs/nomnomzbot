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
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>
/// Pipeline action <c>jar_contribute</c> (economy.md §6): contributes the triggering viewer's currency to a
/// savings jar via <see cref="ISavingsJarService"/> (membership + caps + jar-open enforced in the service).
/// Params: <c>jar_id</c> (guid), <c>amount</c> (positive int). Returns the jar balance after.
/// </summary>
public sealed class JarContributeAction(
    ISavingsJarService jars,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    public string ActionType => "jar_contribute";

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.jar_contribute.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "jar_id",
                PipelineActionFieldKind.SavingsJar,
                Required: true,
                Description: new("pipeline.jar_contribute.jar_id.help")
            ),
            new(
                "amount",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.jar_contribute.amount.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<Guid> viewer = await users.ResolveTriggeringUserIdAsync(ctx, ActionType);
        if (viewer.IsFailure)
            return ActionResult.Failure(viewer.ErrorMessage ?? "jar_contribute failed.");
        if (!OwnedIdCodec.TryDecode(action.GetString("jar_id"), out Guid jarId))
            return ActionResult.Failure("jar_contribute requires a valid 'jar_id'.");

        int amount = action.GetInt("amount");
        if (amount <= 0)
            return ActionResult.Failure("jar_contribute requires a positive 'amount'.");

        Result<JarMovementDto> result = await jars.ContributeAsync(
            await WalletStep.ChannelAsync(db, ctx),
            new(jarId, viewer.Value, amount),
            ctx.CancellationToken
        );
        if (result.IsFailure)
            return ActionResult.Failure(result.ErrorMessage ?? "jar_contribute failed.");

        return ActionResult.Success(result.Value.JarBalanceAfter.ToString());
    }
}
