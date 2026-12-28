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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>Marks one named viewer as suspicious on Twitch, or takes the mark away.</summary>
public sealed class SetSuspiciousAction(
    IPipelinePersonService people,
    IPipelineViewerRecordService records
) : ICommandAction
{
    private const string Monitor = "monitor";
    private const string Restrict = "restrict";
    private const string Clear = "clear";

    private static readonly string[] Choices = [Monitor, Restrict, Clear];

    public string ActionType => "set_suspicious";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_suspicious.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.set_suspicious.user_id.help")),
            new(
                "mark",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Choices,
                Description: new("pipeline.set_suspicious.mark.help")
            ),
        ];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        ModerationStep.ReadChoice(action, "mark") switch
        {
            Monitor => MarkAsync(
                ctx,
                action,
                LowTrustStatuses.ActiveMonitoring,
                "is now monitored"
            ),
            Restrict => MarkAsync(ctx, action, LowTrustStatuses.Restricted, "is now restricted"),
            Clear => PersonStep.RunAsync(
                people,
                ctx,
                action,
                person =>
                    records.ClearSuspiciousAsync(ctx.BroadcasterId, person, ctx.CancellationToken),
                "is no longer marked as suspicious"
            ),
            _ => Task.FromResult(
                ModerationStep.Invalid(ActionType, "choose monitor, restrict or clear")
            ),
        };

    private Task<ActionResult> MarkAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string status,
        string done
    ) =>
        PersonStep.RunAsync(
            people,
            ctx,
            action,
            person =>
                records.SetSuspiciousAsync(
                    ctx.BroadcasterId,
                    person,
                    status,
                    ctx.CancellationToken
                ),
            done
        );
}
