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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Services;

namespace NomNomzBot.Infrastructure.Rewards.PipelineActions;

/// <summary>
/// Pipeline action that marks a channel-point redemption FULFILLED on Twitch, through the same
/// <see cref="IRewardService.SetRedemptionStatusAsync"/> path as the dashboard's button. With nothing filled in it
/// takes the redemption that started the pipeline; see <see cref="RedemptionStep"/> for the other ways to name one.
///
/// Usage examples:
///   { "type": "redemption_fulfill" }
///   { "type": "redemption_fulfill", "viewer": "{args.1}" }
/// </summary>
public sealed class RedemptionFulfillAction(IRewardService rewards, IPipelinePersonService people)
    : ICommandAction
{
    public string ActionType => "redemption_fulfill";

    public LocalizedText Category => new("pipeline.category.rewards");

    public LocalizedText Description => new("pipeline.redemption_fulfill.description");

    public IReadOnlyList<string> OutputVariables => RedemptionStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        RedemptionStep.Fields(
            new("pipeline.redemption_fulfill.viewer.help"),
            new("pipeline.redemption_fulfill.redemption_id.help")
        );

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        RedemptionStep.SettleAsync(new(rewards, people), ctx, action, "FULFILLED", "fulfilled");
}
