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

/// <summary>
/// The shared part of the steps that act on one named viewer: find the viewer, act, report. The viewer is always
/// named in the step; it never falls back to the person who started the run.
/// </summary>
internal static class PersonStep
{
    public const string UserIdField = "user_id";

    private const string StateField = "state";
    private const string On = "on";
    private const string Off = "off";
    private const string UserIdVariable = "moderation.user_id";
    private const string UserNameVariable = "moderation.user_name";

    public static IReadOnlyList<string> OutputVariables => [UserIdVariable, UserNameVariable];

    public static PipelineActionFieldDescriptor UserField(LocalizedText help) =>
        new(
            UserIdField,
            PipelineActionFieldKind.TwitchUser,
            Required: true,
            Templated: true,
            Description: help
        );

    public static PipelineActionFieldDescriptor OnOffField(LocalizedText help) =>
        new(
            StateField,
            PipelineActionFieldKind.Enum,
            Required: true,
            Options: [On, Off],
            Description: help
        );

    public static async Task<ActionResult> RunAsync(
        IPipelinePersonService people,
        PipelineExecutionContext ctx,
        ActionDefinition action,
        Func<PipelinePerson, Task<Result>> act,
        string done
    )
    {
        Result<PipelinePerson> found = await people.FindAsync(
            ctx,
            action.GetString(UserIdField),
            ctx.CancellationToken
        );
        if (found.IsFailure)
            return ModerationStepFailure.From(action.Type, found);

        PipelinePerson person = found.Value;
        Result acted = await act(person);
        if (acted.IsFailure)
            return ModerationStepFailure.From(action.Type, acted);

        Store(ctx, person);
        return ActionResult.Success($"{person.DisplayName} {done}");
    }

    /// <summary>Keeps the viewer for later steps.</summary>
    public static void Store(PipelineExecutionContext ctx, PipelinePerson person)
    {
        ctx.Variables[UserIdVariable] = person.UserId;
        ctx.Variables[UserNameVariable] = person.DisplayName;
    }

    /// <summary>Gives or takes a role. Anything but on or off is a failure, so a typo never takes a role away.</summary>
    public static async Task<ActionResult> RunRoleAsync(
        IPipelinePersonService people,
        PipelineExecutionContext ctx,
        ActionDefinition action,
        Func<PipelinePerson, bool, Task<Result>> setRole,
        string role
    )
    {
        string? state = action.GetString(StateField);
        if (state is not (On or Off))
            return ActionResult.Failure(
                $"{action.Type}: choose on to give the role or off to take it away",
                "VALIDATION_FAILED"
            );

        bool on = state == On;
        string done = on switch
        {
            true => $"is now a {role}",
            false => $"is no longer a {role}",
        };
        return await RunAsync(people, ctx, action, person => setRole(person, on), done);
    }
}
