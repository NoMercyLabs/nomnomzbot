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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using Pronoun = NomNomzBot.Domain.Identity.Entities.Pronoun;
using UserIdentity = NomNomzBot.Domain.Identity.Entities.UserIdentity;

namespace NomNomzBot.Infrastructure.Identity.PipelineActions;

/// <summary>
/// Pipeline action <c>set_pronoun</c> — a moderator overriding ANOTHER viewer's pronoun (the legacy
/// <c>!setpronoun &lt;username&gt; &lt;pronoun&gt;</c> flow). Distinct from the self-service
/// <c>PUT /pronouns/me</c> surface (<see cref="IPronounSelfService"/> only ever acts on the caller): this
/// action resolves a Twitch login to a platform user, then calls the same service on the TARGET's behalf,
/// with <c>ManualOverride: true</c> so the pinned choice sticks until cleared.
///
/// Parameters:
///   username — Twitch login/display name to set the pronoun for (required; a leading @ is tolerated).
///              Supports {variable} substitution — e.g. "{args.1}".
///   pronoun  — pronoun catalog name (e.g. "he/him", "she/her", "they/them"), or "clear"/"reset" to remove
///              the override and return to automatic resolution. Supports {variable} substitution.
///
/// Usage example:
///   { "type": "set_pronoun", "username": "{args.1}", "pronoun": "{args.1}" }
/// </summary>
public sealed class SetPronounAction : ICommandAction
{
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IUserService _users;
    private readonly IPronounSelfService _pronouns;
    private readonly IApplicationDbContext _db;
    private readonly IMentionTargetResolver _mentionTargets;

    public string ActionType => "set_pronoun";

    public LocalizedText Category => new("pipeline.category.identity");

    public LocalizedText Description => new("pipeline.set_pronoun.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "username",
                PipelineActionFieldKind.TwitchUser,
                Required: true,
                Description: new("pipeline.set_pronoun.username.help")
            ),
            new(
                "pronoun",
                PipelineActionFieldKind.Pronoun,
                Required: true,
                Description: new("pipeline.set_pronoun.pronoun.help")
            ),
        ];

    public SetPronounAction(
        ITwitchUsersApi twitchUsers,
        IUserService users,
        IPronounSelfService pronouns,
        IApplicationDbContext db,
        IMentionTargetResolver mentionTargets
    )
    {
        _mentionTargets = mentionTargets;
        _twitchUsers = twitchUsers;
        _users = users;
        _pronouns = pronouns;
        _db = db;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string rawUsername = ResolveVariable(
            action.GetString("username") ?? string.Empty,
            ctx.Variables
        );
        string platform = ctx.TriggeredByPlatform ?? AuthEnums.Platform.Twitch;
        bool onTwitch = platform == AuthEnums.Platform.Twitch;
        string username = onTwitch switch
        {
            true => await _mentionTargets.ResolveLoginAsync(rawUsername, ctx.CancellationToken),
            false => MentionParser.ParseUserMention(rawUsername),
        };
        string pronounArg = ResolveVariable(
                action.GetString("pronoun") ?? string.Empty,
                ctx.Variables
            )
            .Trim();

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pronounArg))
            return ActionResult.Failure(
                "Usage: !setpronoun <username> <pronoun> — e.g. !setpronoun someone he/him, she/her, they/them, or clear"
            );

        Result<PronounTarget> resolved = onTwitch switch
        {
            true => await ResolveTwitchTargetAsync(username, ctx.CancellationToken),
            false => await ResolveIdentityTargetAsync(platform, username, ctx.CancellationToken),
        };
        if (resolved.IsFailure)
            return ActionResult.Failure(resolved.ErrorMessage!);

        Guid targetUserId = resolved.Value.UserId;
        PronounTarget target = resolved.Value;

        if (
            pronounArg.Equals("clear", StringComparison.OrdinalIgnoreCase)
            || pronounArg.Equals("reset", StringComparison.OrdinalIgnoreCase)
        )
        {
            await _pronouns.SetAsync(
                targetUserId,
                new()
                {
                    PronounId = 0,
                    AltPronounId = 0,
                    ManualOverride = false,
                },
                ctx.CancellationToken
            );
            return ActionResult.Success(
                $"Cleared pronoun override for {target.DisplayName}. Will use their alejo.io setting next time."
            );
        }

        Pronoun? pronoun = await _db.Pronouns.FirstOrDefaultAsync(
            p => p.Name.ToLower() == pronounArg.ToLower(),
            ctx.CancellationToken
        );
        if (pronoun is null)
        {
            string available = string.Join(", ", _db.Pronouns.Select(p => p.Name));
            return ActionResult.Failure($"Unknown pronoun '{pronounArg}'. Available: {available}");
        }

        UserPronounDto? result = await _pronouns.SetAsync(
            targetUserId,
            new() { PronounId = pronoun.Id, ManualOverride = true },
            ctx.CancellationToken
        );
        if (result is null)
            return ActionResult.Failure("set_pronoun: failed to set pronoun");

        return ActionResult.Success(
            $"Set pronouns for {target.DisplayName} to {pronoun.Name} ({pronoun.Subject}/{pronoun.Object})."
        );
    }

    private sealed record PronounTarget(Guid UserId, string DisplayName);

    private async Task<Result<PronounTarget>> ResolveTwitchTargetAsync(
        string username,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchUser>> lookup = await _twitchUsers.GetUsersByLoginsAsync(
            [username.ToLowerInvariant()],
            ct
        );
        TwitchUser? target = lookup.IsSuccess ? lookup.Value.FirstOrDefault() : null;
        if (target is null)
            return Result.Failure<PronounTarget>($"Could not find user '{username}'.");

        Result<UserDto> user = await _users.GetOrCreateAsync(
            target.Id,
            target.Login,
            target.DisplayName,
            cancellationToken: ct
        );
        if (user.IsFailure || !Guid.TryParse(user.Value.Id, out Guid targetUserId))
            return Result.Failure<PronounTarget>(
                user.ErrorMessage ?? "set_pronoun: could not resolve the target user"
            );

        return Result.Success(new PronounTarget(targetUserId, target.DisplayName));
    }

    // A viewer of another platform is found by that platform's own identity row, by handle or display name.
    // Two matches are refused: the pronoun would land on a guess.
    private async Task<Result<PronounTarget>> ResolveIdentityTargetAsync(
        string platform,
        string username,
        CancellationToken ct
    )
    {
        string name = username.ToLowerInvariant();
        List<UserIdentity> matches = await _db
            .UserIdentities.Where(i =>
                i.Provider == platform
                && (
                    i.ProviderUsername.ToLower() == name
                    || (i.ProviderDisplayName != null && i.ProviderDisplayName.ToLower() == name)
                )
            )
            .Take(2)
            .ToListAsync(ct);
        if (matches.Count != 1)
            return Result.Failure<PronounTarget>($"Could not find user '{username}'.");

        return Result.Success(
            new PronounTarget(
                matches[0].UserId,
                matches[0].ProviderDisplayName ?? matches[0].ProviderUsername
            )
        );
    }

    private static string ResolveVariable(string value, IDictionary<string, string> variables)
    {
        if (!value.StartsWith('{') || !value.EndsWith('}'))
            return value;
        variables.TryGetValue(value[1..^1], out string? resolved);
        return resolved ?? string.Empty;
    }
}
