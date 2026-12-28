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

/// <summary>
/// Adds the channel's lockdown length to the running lockdown, up to the longest the spam settings allow.
/// <c>lockdown.minutes</c> holds how many minutes are left.
/// </summary>
public sealed class ExtendLockdownAction(IPipelineRoomService room, TimeProvider time)
    : ICommandAction
{
    public string ActionType => "extend_lockdown";

    public IReadOnlyList<string> OutputVariables => [LockdownStepWords.MinutesVariable];

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.extend_lockdown.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<LockdownWindowStatus> extended = await room.ExtendLockdownAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (extended.IsFailure)
            return ModerationStep.Failed(ActionType, extended);

        int minutes = LockdownStepWords.StoreMinutesLeft(ctx, extended.Value, time);
        return ActionResult.Success($"lockdown is on for {minutes} more minutes");
    }
}
