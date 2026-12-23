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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Identity.PipelineActions;

/// <summary>
/// Who a step with a <c>target_variable</c> setting acts on (default <c>target.id</c>), and the name its
/// reply uses for that person.
/// </summary>
internal static class PipelineTargetResolver
{
    public static async Task<Result<(Guid UserId, string Label)>> ResolveAsync(
        IUserService users,
        PipelineExecutionContext run,
        ActionDefinition action,
        string verb
    )
    {
        string targetVariable = action.GetString("target_variable") ?? "target.id";
        string? targetId = run.Variables.GetValueOrDefault(targetVariable);
        if (string.IsNullOrWhiteSpace(targetId))
            return Result.Failure<(Guid, string)>(
                $"{verb}: no target — mention a user with @name",
                "VALIDATION_FAILED"
            );

        string unresolved = $"{verb}: the target user could not be resolved";

        // A Guid is our own user id (a script or widget run), never a platform id: it would mint a user.
        if (Guid.TryParse(targetId, out _))
            return Result.Failure<(Guid, string)>(unresolved, "VALIDATION_FAILED");

        Result<UserDto> user = await users.GetOrCreateStepTargetAsync(run, targetId);
        if (user.IsFailure)
            return Result.Failure<(Guid, string)>(user.ErrorMessage ?? unresolved, user.ErrorCode);
        if (!Guid.TryParse(user.Value.Id, out Guid userId))
            return Result.Failure<(Guid, string)>(unresolved, "VALIDATION_FAILED");

        return Result.Success((userId, LabelOf(run, targetId, user.Value)));
    }

    private static string LabelOf(PipelineExecutionContext run, string targetId, UserDto user)
    {
        if (
            targetId == run.Variables.GetValueOrDefault("target.id")
            && run.Variables.GetValueOrDefault("target.display") is { } mentioned
        )
            return mentioned;

        return string.IsNullOrWhiteSpace(user.DisplayName) ? targetId : user.DisplayName;
    }
}
