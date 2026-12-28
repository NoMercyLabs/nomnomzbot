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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>
/// Restores the last group of accounts that was blocked as follow bots. <c>follow_bots.restored</c> and
/// <c>follow_bots.failed</c> hold how many came back and how many did not.
/// </summary>
public sealed class RestoreFollowBotsAction(IPipelineSpamService spam) : ICommandAction
{
    private const string RestoredVariable = "follow_bots.restored";
    private const string FailedVariable = "follow_bots.failed";

    public string ActionType => "restore_follow_bots";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.restore_follow_bots.description");

    public IReadOnlyList<string> OutputVariables => [RestoredVariable, FailedVariable];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<FollowBotRestoreDto> result = await spam.RestoreLastFollowBotsAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (result.IsFailure)
            return ModerationStepFailure.From(ActionType, result);

        FollowBotRestoreDto group = result.Value;
        ctx.Variables[RestoredVariable] = group.Restored.ToString(CultureInfo.InvariantCulture);
        ctx.Variables[FailedVariable] = group.Failed.ToString(CultureInfo.InvariantCulture);
        return ActionResult.Success(
            group.Failed switch
            {
                0 => $"{group.Restored} accounts restored",
                _ =>
                    $"{group.Restored} accounts restored, {group.Failed} not: {group.RefusalReason}",
            }
        );
    }
}
