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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Ends the running lockdown and puts every room setting back as it was.</summary>
public sealed class EndLockdownAction(IPipelineRoomService room) : ICommandAction
{
    public string ActionType => "end_lockdown";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.end_lockdown.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<LockdownWindowStatus> ended = await room.EndLockdownAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (ended.IsFailure)
            return ModerationStep.Failed(ActionType, ended);

        string stillTight = LockdownStepWords.NamesOf(ended.Value.RestorationFailed);
        return ActionResult.Success(
            stillTight.Length switch
            {
                0 => "lockdown ended, the room is back as it was",
                _ =>
                    $"lockdown ended, but still tight: {stillTight}. The bot tries again by itself",
            }
        );
    }
}
