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

/// <summary>Adds a moderator note about one named viewer.</summary>
public sealed class AddViewerNoteAction(
    IPipelinePersonService people,
    IPipelineViewerRecordService records
) : ICommandAction
{
    public string ActionType => "add_viewer_note";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.add_viewer_note.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            PersonStep.UserField(new("pipeline.add_viewer_note.user_id.help")),
            new(
                "note",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.add_viewer_note.note.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string note = (action.GetString("note") ?? string.Empty).Trim();
        // A variable nobody filled in stays in the text as written, for example {args.2+}.
        if (note.Length == 0 || note.Contains('{'))
            return ModerationStep.Invalid(
                ActionType,
                "the note has no text. Type it after the name, or fill it in in the step"
            );

        return await PersonStep.RunAsync(
            people,
            ctx,
            action,
            async person =>
                await records.AddNoteAsync(
                    ctx.BroadcasterId,
                    person,
                    new() { Content = note },
                    ctx.CancellationToken
                ),
            "has a new note"
        );
    }
}
