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

/// <summary>Turns Twitch's Shield Mode on or off.</summary>
public sealed class SetShieldModeAction(IPipelineRoomService room) : ICommandAction
{
    public string ActionType => "set_shield_mode";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_shield_mode.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ModerationStep.States,
                Description: new("pipeline.set_shield_mode.state.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (ModerationStep.ReadState(action) is not bool on)
            return ModerationStep.Invalid(ActionType, "choose on or off");

        Result changed = await room.SetShieldModeAsync(
            ctx.BroadcasterId,
            on,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success(on ? "Shield Mode is on" : "Shield Mode is off"),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }
}
