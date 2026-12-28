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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Which Twitch account a step field points at. A person from Kick or YouTube is never looked up on Twitch by
/// their number or name: only the Twitch account the bot knows for them counts.
/// </summary>
internal static class StepTwitchAccount
{
    /// <summary>
    /// The text to look up on Twitch, or null when the field names a person without a known Twitch account.
    /// <paramref name="trustUnknownName"/> says whether a name from a Kick or YouTube run that the bot knows
    /// nobody by may still be read as a Twitch name.
    /// </summary>
    public static async Task<string?> TwitchAccountOfFieldAsync(
        this IApplicationDbContext db,
        PipelineExecutionContext run,
        string field,
        string filledIn,
        bool trustUnknownName
    )
    {
        string named = filledIn.Trim().TrimStart('@');
        bool isOwnValue = named == run.TriggeredByUserId || run.IsNameOfTriggeringUser(named);
        string platform = run.PlatformOfTriggeringUser();
        if (!isOwnValue && NamesLookedUpPerson(run, named))
        {
            // The lookup step also finds a Twitch person by a name that was typed on another platform.
            string? foundId = TwitchNumber(run.Variables.GetValueOrDefault("user.id"));
            bool isSure =
                trustUnknownName
                || platform == AuthEnums.Platform.Twitch
                || await db.IsTwitchPersonKnownOnAsync(platform, foundId, run.CancellationToken);
            return isSure ? foundId : null;
        }

        if (run.PlatformOfNamedPerson(field, filledIn) != AuthEnums.Platform.Twitch)
            return NullWhenEmpty(await db.TwitchIdOfTriggeringUserAsync(run));

        if (platform == AuthEnums.Platform.Twitch || !ComesFromTheRun(run, field, named))
            return filledIn;

        List<string?> known = await db.TwitchIdsOfNameAsync(
            platform,
            TypedName(run, field, named),
            run.CancellationToken
        );
        return known.Count switch
        {
            0 => trustUnknownName ? filledIn : null,
            1 => NullWhenEmpty(known[0]),
            _ => null,
        };
    }

    /// <summary>
    /// The Twitch ids of the people who have this name on a platform: one entry per person, null for a person
    /// without a known Twitch account, at most two.
    /// </summary>
    public static Task<List<string?>> TwitchIdsOfNameAsync(
        this IApplicationDbContext db,
        string platform,
        string name,
        CancellationToken cancellationToken
    )
    {
        string lowered = name.ToLowerInvariant();
        return db
            .Users.Where(user =>
                db.UserIdentities.Any(identity =>
                    identity.UserId == user.Id
                    && identity.Provider == platform
                    && (
                        identity.ProviderUsername.ToLower() == lowered
                        || (
                            identity.ProviderDisplayName != null
                            && identity.ProviderDisplayName.ToLower() == lowered
                        )
                    )
                )
            )
            .Select(user => user.TwitchUserId)
            .Take(2)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The linked Twitch id of the one person who has this name on a platform, or null when nobody or more than
    /// one person has it, or when the bot knows no Twitch account for them.
    /// </summary>
    public static async Task<string?> LinkedTwitchIdOfNameAsync(
        this IApplicationDbContext db,
        string platform,
        string name,
        CancellationToken cancellationToken
    )
    {
        List<string?> known = await db.TwitchIdsOfNameAsync(platform, name, cancellationToken);
        return known.Count == 1 ? NullWhenEmpty(known[0]) : null;
    }

    private static Task<bool> IsTwitchPersonKnownOnAsync(
        this IApplicationDbContext db,
        string platform,
        string? twitchId,
        CancellationToken cancellationToken
    ) =>
        db.Users.AnyAsync(
            user =>
                user.TwitchUserId == twitchId
                && db.UserIdentities.Any(identity =>
                    identity.UserId == user.Id && identity.Provider == platform
                ),
            cancellationToken
        );

    // The lookup step puts the person it found in these variables, over those of the person who started the run.
    private static bool NamesLookedUpPerson(PipelineExecutionContext run, string named) =>
        run.Variables.GetValueOrDefault("user.found") == "true"
        && (
            Matches(run, "user.id", named)
            || Matches(run, "user.login", named)
            || Matches(run, "user.display_name", named)
        );

    // A literal that the streamer wrote is a Twitch name; a variable or a typed word can be a local one.
    private static bool ComesFromTheRun(PipelineExecutionContext run, string field, string named) =>
        field.Contains('{')
        || run.Variables.Any(variable =>
            (variable.Key.StartsWith("args") || variable.Key.StartsWith("target"))
            && string.Equals(
                variable.Value.Trim().TrimStart('@'),
                named,
                StringComparison.OrdinalIgnoreCase
            )
        );

    // {target.id} can already hold a Twitch number that was found by name, so the typed name decides.
    private static string TypedName(PipelineExecutionContext run, string field, string named) =>
        field.Contains("{target", StringComparison.OrdinalIgnoreCase) switch
        {
            true => (
                run.Variables.GetValueOrDefault("target.name")
                ?? run.Variables.GetValueOrDefault("target")
                ?? named
            ).TrimStart('@'),
            false => named,
        };

    private static bool Matches(PipelineExecutionContext run, string variable, string named) =>
        string.Equals(
            run.Variables.GetValueOrDefault(variable),
            named,
            StringComparison.OrdinalIgnoreCase
        );

    private static string? TwitchNumber(string? id) =>
        !string.IsNullOrEmpty(id) && id.All(char.IsAsciiDigit) ? id : null;

    private static string? NullWhenEmpty(string? id) => string.IsNullOrEmpty(id) ? null : id;
}
