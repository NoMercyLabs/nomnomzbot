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

/// <summary>Reports one named viewer to the moderators. It bans nobody.</summary>
public sealed class ReportViewerAction(
    IPipelinePersonService people,
    IPipelineReportService reports
) : ICommandAction
{
    public string ActionType => "report_viewer";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.report_viewer.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.report_viewer.user_id.help")),
            new(
                "reason",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.report_viewer.reason.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string reason = action.GetText("reason");
        // A variable nobody filled in stays in the text as written, for example {args.2+}.
        if (reason.Length == 0 || reason.Contains('{'))
            return ModerationStep.Invalid(
                ActionType,
                "the report has no reason. Type it after the name, or fill it in in the step"
            );

        return await PersonStep.RunAsync(
            people,
            ctx,
            action,
            person => reports.FileAsync(ctx, person, reason, ctx.CancellationToken),
            "is reported to the moderators"
        );
    }
}
