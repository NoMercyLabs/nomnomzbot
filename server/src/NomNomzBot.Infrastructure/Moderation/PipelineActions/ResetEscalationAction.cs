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

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Forgets the earlier offenses of one named viewer, so the next one starts at the first step.</summary>
public sealed class ResetEscalationAction(
    IPipelinePersonService people,
    IPipelineViewerRecordService records
) : ICommandAction
{
    public string ActionType => "reset_escalation";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.reset_escalation.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [PersonStep.UserField(new("pipeline.reset_escalation.user_id.help"))];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        PersonStep.RunAsync(
            people,
            ctx,
            action,
            person =>
                records.ResetEscalationAsync(ctx.BroadcasterId, person, ctx.CancellationToken),
            "starts again with no offenses"
        );
}
