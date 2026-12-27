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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Identity.PipelineActions;

/// <summary>
/// Pipeline action <c>lookup_user</c> — looks one viewer up in the stored user data (the source the viewer profile reads) by login or platform user id and keeps the result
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

    private readonly IApplicationDbContext _db;

    public LookupUserAction(IApplicationDbContext db)
    {
        _db = db;
    }

    public string ActionType => "lookup_user";

    public IReadOnlyList<string> OutputVariables =>
        [AvatarVariable, IdVariable, LoginVariable, DisplayNameVariable, FoundVariable];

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

        User? found = await FindAsync(ctx, query);

        ctx.Variables[FoundVariable] = found is null ? "false" : "true";
        ctx.Variables[AvatarVariable] = found?.ProfileImageUrl ?? string.Empty;
        ctx.Variables[IdVariable] = found?.TwitchUserId ?? found?.Id.ToString() ?? string.Empty;
        ctx.Variables[LoginVariable] = found?.Username ?? string.Empty;
        ctx.Variables[DisplayNameVariable] = found?.DisplayName ?? string.Empty;

        return ActionResult.Success($"lookup_user:{query}");
    }

    private async Task<User?> FindAsync(PipelineExecutionContext ctx, string query)
    {
        // The run's own viewer: their id belongs to the platform the run came from.
        string platform = ctx.TriggeredByPlatform ?? AuthEnums.Platform.Twitch;
        if (platform != AuthEnums.Platform.Twitch && query == ctx.TriggeredByUserId)
            return await _db.UsersOnPlatform(platform, query)
                .AsNoTracking()
                .FirstOrDefaultAsync(ctx.CancellationToken);

        // A login can be all digits, so the platform id and the login are both matched; the id match wins.
        string login = query.ToLowerInvariant();
        return await _db
            .Users.AsNoTracking()
            .Where(u => u.TwitchUserId == query || u.UsernameNormalized == login)
            .OrderBy(u => u.TwitchUserId == query ? 0 : 1)
            .FirstOrDefaultAsync(ctx.CancellationToken);
    }
}
