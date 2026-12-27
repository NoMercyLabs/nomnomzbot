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
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Removes every message from the chat. Twitch only.</summary>
public sealed class ClearChatAction(IPipelineRoomService room) : ICommandAction
{
    public string ActionType => "clear_chat";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.clear_chat.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result cleared = await room.ClearChatAsync(ctx.BroadcasterId, ctx.CancellationToken);
        return cleared.IsSuccess switch
        {
            true => ActionResult.Success("chat cleared"),
            false => ModerationStep.Failed(ActionType, cleared),
        };
    }
}
