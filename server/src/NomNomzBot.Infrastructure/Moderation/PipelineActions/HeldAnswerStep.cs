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

/// <summary>The shared part of the steps that approve or deny something of a viewer that waits for a moderator.</summary>
internal static class HeldAnswerStep
{
    private const string AnswerField = "answer";
    private const string Approve = "approve";
    private const string Deny = "deny";

    public static PipelineActionFieldDescriptor Field(LocalizedText help) =>
        new(
            AnswerField,
            PipelineActionFieldKind.Enum,
            Required: true,
            Options: [Approve, Deny],
            Description: help
        );

    /// <summary>Answers for the named viewer. Anything but approve or deny is a failure, so a typo never approves.</summary>
    public static async Task<ActionResult> RunAsync(
        IPipelinePersonService people,
        PipelineExecutionContext ctx,
        ActionDefinition action,
        Func<PipelinePerson, bool, Task<Result>> answer,
        string subject
    )
    {
        string? choice = ModerationStep.ReadChoice(action, AnswerField);
        if (choice is not (Approve or Deny))
            return ModerationStep.Invalid(action.Type, "choose approve or deny");

        bool approve = choice == Approve;
        string done = approve switch
        {
            true => $"has an approved {subject}",
            false => $"has a denied {subject}",
        };
        return await PersonStep.RunAsync(
            people,
            ctx,
            action,
            person => answer(person, approve),
            done
        );
    }
}
