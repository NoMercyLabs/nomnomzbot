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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Identity.PipelineActions;

/// <summary>
/// Pipeline action <c>lookup_user</c> — looks one viewer up by login or Twitch user id and keeps the result
/// in run variables for later steps: <c>user.avatar</c> (the profile image URL), <c>user.id</c>,
/// <c>user.login</c>, <c>user.display_name</c> and <c>user.found</c> (<c>true</c>/<c>false</c>). A viewer who
/// does not exist is not an error: <c>user.found</c> is <c>false</c>, the other variables are cleared, and the
/// run continues so a later step can branch on it.
///
/// Parameters:
///   user — login (a leading @ is tolerated) or numeric user id. Template variables are resolved by the
///          engine before this action runs — e.g. "{args.1}".
/// </summary>
public sealed class LookupUserAction : ICommandAction
{
    private const string AvatarVariable = "user.avatar";
    private const string IdVariable = "user.id";
    private const string LoginVariable = "user.login";
    private const string DisplayNameVariable = "user.display_name";
    private const string FoundVariable = "user.found";

    private readonly ITwitchUsersApi _twitchUsers;

    public LookupUserAction(ITwitchUsersApi twitchUsers)
    {
        _twitchUsers = twitchUsers;
    }

    public string ActionType => "lookup_user";

    public LocalizedText Category => new("pipeline.category.identity");

    public LocalizedText Description => new("pipeline.lookup_user.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "user",
                PipelineActionFieldKind.TwitchUser,
                Required: true,
                Description: new("pipeline.lookup_user.user.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string query = MentionParser.ParseUserMention(action.GetString("user"));
        if (string.IsNullOrWhiteSpace(query))
            return ActionResult.Failure("lookup_user requires a 'user' parameter (a login or id).");

        bool isId = query.All(char.IsAsciiDigit);
        Result<IReadOnlyList<TwitchUser>> lookup = isId switch
        {
            true => await _twitchUsers.GetUsersByIdsAsync([query], ctx.CancellationToken),
            false => await _twitchUsers.GetUsersByLoginsAsync(
                [query.ToLowerInvariant()],
                ctx.CancellationToken
            ),
        };

        TwitchUser? found = lookup.IsSuccess ? lookup.Value.FirstOrDefault() : null;
        ctx.Variables[FoundVariable] = found is null ? "false" : "true";
        ctx.Variables[AvatarVariable] = found?.ProfileImageUrl ?? string.Empty;
        ctx.Variables[IdVariable] = found?.Id ?? string.Empty;
        ctx.Variables[LoginVariable] = found?.Login ?? string.Empty;
        ctx.Variables[DisplayNameVariable] = found?.DisplayName ?? string.Empty;

        return ActionResult.Success($"lookup_user:{query}");
    }
}
