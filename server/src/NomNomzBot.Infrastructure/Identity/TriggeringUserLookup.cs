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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The one way a chat command or pipeline run turns an external user id into our user. An external id is only
/// unique together with its platform, so every lookup here names the platform the id came from.
/// </summary>
internal static class TriggeringUserLookup
{
    /// <summary>The user who typed the command.</summary>
    public static Task<Result<UserDto>> GetOrCreateTriggeringUserAsync(
        this IUserService users,
        BuiltinCommandContext context,
        CancellationToken cancellationToken
    ) =>
        users.GetOrCreateAsync(
            context.TriggeringUserId,
            context.TriggeringUserLogin,
            context.TriggeringUserDisplayName,
            context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
            cancellationToken
        );

    /// <summary>The user who started the pipeline run.</summary>
    public static Task<Result<UserDto>> GetOrCreateTriggeringUserAsync(
        this IUserService users,
        PipelineExecutionContext run
    ) =>
        users.GetOrCreateAsync(
            run.TriggeredByUserId,
            run.Variables.GetValueOrDefault("user.name") ?? run.TriggeredByDisplayName,
            run.TriggeredByDisplayName,
            run.PlatformOfTriggeringUser(),
            run.CancellationToken
        );

    /// <summary>
    /// Our id of the user who started the run. A redemption already carries it; a chat message carries the
    /// platform's id. <paramref name="verb"/> names the step in the error.
    /// </summary>
    public static async Task<Result<Guid>> ResolveTriggeringUserIdAsync(
        this IUserService users,
        PipelineExecutionContext run,
        string verb
    )
    {
        if (Guid.TryParse(run.TriggeredByUserId, out Guid alreadyGuid))
            return Result.Success(alreadyGuid);

        // Some events start a run without a person.
        if (string.IsNullOrWhiteSpace(run.TriggeredByUserId))
            return Result.Failure<Guid>(
                $"{verb} requires a valid triggering viewer.",
                "VALIDATION_FAILED"
            );

        return ToUserId(await users.GetOrCreateTriggeringUserAsync(run), verb);
    }

    /// <summary>Our id of a looked-up user, or a failure that names the step.</summary>
    public static Result<Guid> ToUserId(Result<UserDto> user, string verb)
    {
        if (user.IsFailure)
            return Result.Failure<Guid>(
                user.ErrorMessage ?? $"{verb}: the viewer could not be resolved.",
                user.ErrorCode
            );
        return Guid.TryParse(user.Value.Id, out Guid id) switch
        {
            true => Result.Success(id),
            false => Result.Failure<Guid>(
                $"{verb}: the viewer could not be resolved.",
                "VALIDATION_FAILED"
            ),
        };
    }

    /// <summary>The platform the id of the person who started the run belongs to.</summary>
    public static string PlatformOfTriggeringUser(this PipelineExecutionContext run) =>
        run.TriggeredByPlatform
        ?? run.Variables.GetValueOrDefault("user.provider")
        ?? AuthEnums.Platform.Twitch;

    /// <summary>The platform of an id an action is aimed at; a mention is looked up on Twitch.</summary>
    public static string PlatformOfTarget(this PipelineExecutionContext run, string targetId) =>
        IsTriggeringUser(run, targetId) switch
        {
            true => run.PlatformOfTriggeringUser(),
            false => AuthEnums.Platform.Twitch,
        };

    /// <summary>
    /// The platform of the person a step field names. A field such as <c>{user.name}</c> means the person who
    /// started the run, also when it holds their name: a name can be somebody else on Twitch too.
    /// </summary>
    public static string PlatformOfNamedPerson(
        this PipelineExecutionContext run,
        string field,
        string filledIn
    )
    {
        string bare = field.Trim().TrimStart('@');
        string subject = bare.StartsWith('{') switch
        {
            true => bare.Trim('{', '}', ' ').Split('.')[0].ToLowerInvariant(),
            false => string.Empty,
        };
        string name = subject switch
        {
            "target" => run.Variables.GetValueOrDefault("target.name") ?? filledIn,
            _ => filledIn,
        };
        if (subject == "user" || run.IsNameOfTriggeringUser(name))
            return run.PlatformOfTriggeringUser();

        return run.PlatformOfTarget(
            subject switch
            {
                "target" => run.Variables.GetValueOrDefault("target.id") ?? filledIn,
                _ => filledIn,
            }
        );
    }

    /// <summary>True when the text is the login or the shown name of the person who started the run.</summary>
    public static bool IsNameOfTriggeringUser(this PipelineExecutionContext run, string text)
    {
        string name = text.Trim().TrimStart('@');
        return name.Length > 0
            && (
                string.Equals(name, run.TriggeredByDisplayName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    name,
                    run.Variables.GetValueOrDefault("user.name"),
                    StringComparison.OrdinalIgnoreCase
                )
            );
    }

    /// <summary>The Twitch id of the person who started the run, or null when the bot knows none.</summary>
    public static Task<string?> TwitchIdOfTriggeringUserAsync(
        this IApplicationDbContext db,
        PipelineExecutionContext run
    )
    {
        IQueryable<User> person = Guid.TryParse(run.TriggeredByUserId, out Guid known) switch
        {
            true => db.Users.Where(user => user.Id == known),
            false => db.UsersOnPlatform(run.PlatformOfTriggeringUser(), run.TriggeredByUserId),
        };
        return person.Select(user => user.TwitchUserId).FirstOrDefaultAsync(run.CancellationToken);
    }

    /// <summary>
    /// The user an action is aimed at. A mention is looked up on Twitch, so its id is a Twitch id; the person
    /// who started the run keeps their own platform.
    /// </summary>
    public static Task<Result<UserDto>> GetOrCreateTargetUserAsync(
        this IUserService users,
        PipelineExecutionContext run,
        string targetId,
        string login,
        string displayName
    ) =>
        IsTriggeringUser(run, targetId) switch
        {
            true => users.GetOrCreateTriggeringUserAsync(run),
            false => users.GetOrCreateAsync(
                targetId,
                login,
                displayName,
                AuthEnums.Platform.Twitch,
                run.CancellationToken
            ),
        };

    /// <summary>
    /// The user behind an id a step was pointed at. The mention's names go only to the mentioned id; any
    /// other person keeps the name already known for them.
    /// </summary>
    public static Task<Result<UserDto>> GetOrCreateStepTargetAsync(
        this IUserService users,
        PipelineExecutionContext run,
        string targetId
    )
    {
        if (targetId == run.Variables.GetValueOrDefault("target.id"))
        {
            string login = run.Variables.GetValueOrDefault("target.name") ?? targetId;
            string display =
                run.Variables.GetValueOrDefault("target.display")
                ?? run.Variables.GetValueOrDefault("target")
                ?? login;

            return users.GetOrCreateTargetUserAsync(run, targetId, login, display);
        }

        return (targetId == run.TriggeredByUserId) switch
        {
            true => users.GetOrCreateTriggeringUserAsync(run),
            false => users.GetOrCreateByPlatformIdAsync(
                targetId,
                AuthEnums.Platform.Twitch,
                run.CancellationToken
            ),
        };
    }

    // A mentioned Twitch user can hold the same number as the chatter; their different name tells them apart.
    private static bool IsTriggeringUser(PipelineExecutionContext run, string targetId)
    {
        if (targetId != run.TriggeredByUserId)
            return false;
        if (run.Variables.GetValueOrDefault("target.id") != targetId)
            return true;

        string? targetName = run.Variables.GetValueOrDefault("target.name");
        return targetName is null
            || string.Equals(
                targetName,
                run.Variables.GetValueOrDefault("user.name") ?? run.TriggeredByDisplayName,
                StringComparison.OrdinalIgnoreCase
            );
    }
}
