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
/// Pipeline action that refunds a channel-point redemption (CANCELED on Twitch: the viewer's points come back),
/// through the same <see cref="IRewardService.SetRedemptionStatusAsync"/> path as the dashboard's button. With
/// nothing filled in it takes the redemption that started the pipeline, for example when a song could not be
/// queued; see <see cref="RedemptionStep"/> for the other ways to name one.
///
/// Usage examples:
///   { "type": "redemption_refund" }
///   { "type": "redemption_refund", "viewer": "{args.1}" }
/// </summary>
public sealed class RedemptionRefundAction(IRewardService rewards, IPipelinePersonService people)
    : ICommandAction
{
    public string ActionType => "redemption_refund";

    public LocalizedText Category => new("pipeline.category.rewards");

    public LocalizedText Description => new("pipeline.redemption_refund.description");

    public IReadOnlyList<string> OutputVariables => RedemptionStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        RedemptionStep.Fields(
            new("pipeline.redemption_refund.viewer.help"),
            new("pipeline.redemption_refund.redemption_id.help")
        );

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        RedemptionStep.SettleAsync(new(rewards, people), ctx, action, "CANCELED", "refunded");
}
