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

/// <summary>
/// Sets the overall level of Twitch's AutoMod, from 0 (off) to 4 (strictest). Anything else is a failure and never
/// the nearest level, because the nearest one could be 0.
/// </summary>
public sealed class SetAutomodLevelAction(IPipelineRoomService room) : ICommandAction
{
    // Not "level": that field is called "Trust level" on the step form.
    private const string LevelField = "automod_level";
    private const int MaxLevel = 4;

    public string ActionType => "set_automod_level";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_automod_level.description");

    // Not templated: only the streamer sets how strict AutoMod is, never a word from chat.
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                LevelField,
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.set_automod_level.automod_level.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        double? typed = action.GetDouble(LevelField);
        if (typed is not (>= 0 and <= MaxLevel) || !double.IsInteger(typed.Value))
            return ModerationStep.Invalid(
                ActionType,
                $"choose a whole number from 0 to {MaxLevel}. 0 turns AutoMod off"
            );

        int level = (int)typed.Value;
        Result changed = await room.SetAutomodLevelAsync(
            ctx.BroadcasterId,
            level,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"AutoMod is on level {level}"),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }
}
