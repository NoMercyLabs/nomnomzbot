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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Jobs;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// !update — re-reads a viewer's Twitch profile on demand (old-bot parity): display name, login AND
/// avatar, through the same <see cref="UserProfileHydrationService.ApplyProfile"/> the background refresh
/// uses, so the on-demand path can never drift from the periodic one or leave a stale avatar behind.
/// Always available as a system built-in (rate-limited via <see cref="DefaultUserCooldownSeconds"/>, not a
/// deletable per-channel command). Self-service by default; naming another user requires moderator+.
/// </summary>
public sealed class UpdateUserInfoBuiltin : IBuiltinCommand
{
    private const int ModeratorLevel = 10;

    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IUserService _users;
    private readonly IApplicationDbContext _db;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IMentionTargetResolver _mentionTargets;

    public UpdateUserInfoBuiltin(
        ITwitchUsersApi twitchUsers,
        IUserService users,
        IApplicationDbContext db,
        IBuiltinResponseComposer composer,
        IMentionTargetResolver mentionTargets
    )
    {
        _twitchUsers = twitchUsers;
        _users = users;
        _db = db;
        _composer = composer;
        _mentionTargets = mentionTargets;
    }

    public string BuiltinKey => "update";
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [CommandArgument.User(required: false)];

    // Kick and YouTube give the bot only the names in the chat message; those are saved here.
    private async Task<string?> RefreshOwnNamesAsync(
        BuiltinCommandContext context,
        string platform,
        CancellationToken ct
    )
    {
        await _users.GetOrCreateTriggeringUserAsync(context, ct);
        return await _db.UsersOnPlatform(platform, context.TriggeringUserId)
            .Select(user => user.TwitchUserId)
            .FirstOrDefaultAsync(ct);
    }

    private Task<string> ComposeOwnTwitchUnknownAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    ) =>
        _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                Slot = BuiltinResponseSlots.UpdateUserInfo.OwnTwitchUnknown,
                NeutralFallback =
                    $"@{context.TriggeringUserChatName} I can only read your name here. For the rest of your profile I need your Twitch account, and I don't know it.",
                Variables = new Dictionary<string, string>
                {
                    ["user"] = context.TriggeringUserChatName,
                },
            },
            ct
        );

    private Task<string> ComposeOtherTwitchUnknownAsync(
        BuiltinCommandContext context,
        string login,
        CancellationToken ct
    ) =>
        _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                Slot = BuiltinResponseSlots.UpdateUserInfo.OtherTwitchUnknown,
                NeutralFallback =
                    $"I can only read profiles from Twitch, and I don't know a Twitch account for {login}.",
                Variables = new Dictionary<string, string> { ["user"] = login },
            },
            ct
        );

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string requestedLogin = (
            await _mentionTargets.ResolveLoginAsync(context.Args, ct)
        ).ToLowerInvariant();
        bool targetsSomeoneElse =
            requestedLogin.Length > 0
            && !requestedLogin.Equals(
                context.TriggeringUserLogin,
                StringComparison.OrdinalIgnoreCase
            );

        if (targetsSomeoneElse && context.RoleLevel < ModeratorLevel)
        {
            string ownInfoOnly = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.AsRefused().BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                    Slot = BuiltinResponseSlots.UpdateUserInfo.OwnInfoOnly,
                    NeutralFallback =
                        $"@{context.TriggeringUserChatName} you can only update your own info, or be a mod to update others.",
                    Variables = new Dictionary<string, string>
                    {
                        ["user"] = context.TriggeringUserChatName,
                    },
                },
                ct
            );
            return Result.Success(ownInfoOnly);
        }

        string login = targetsSomeoneElse ? requestedLogin : context.TriggeringUserLogin;
        if (string.IsNullOrWhiteSpace(login))
        {
            string loginUnresolved = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                    Slot = BuiltinResponseSlots.UpdateUserInfo.LoginUnresolved,
                    NeutralFallback =
                        $"@{context.TriggeringUserChatName} could not resolve your Twitch login.",
                    Variables = new Dictionary<string, string>
                    {
                        ["user"] = context.TriggeringUserChatName,
                    },
                },
                ct
            );
            return Result.Success(loginUnresolved);
        }

        string platform = context.TriggeringPlatform ?? AuthEnums.Platform.Twitch;
        string? linkedTwitchId = null;
        if (platform != AuthEnums.Platform.Twitch)
        {
            linkedTwitchId = targetsSomeoneElse switch
            {
                true => await _db.LinkedTwitchIdOfNameAsync(platform, login, ct),
                false => await RefreshOwnNamesAsync(context, platform, ct),
            };
            if (string.IsNullOrEmpty(linkedTwitchId))
                return Result.Success(
                    targetsSomeoneElse switch
                    {
                        true => await ComposeOtherTwitchUnknownAsync(context, login, ct),
                        false => await ComposeOwnTwitchUnknownAsync(context, ct),
                    }
                );
        }

        Result<IReadOnlyList<TwitchUser>> lookup = linkedTwitchId switch
        {
            null => await _twitchUsers.GetUsersByLoginsAsync([login], ct),
            _ => await _twitchUsers.GetUsersByIdsAsync([linkedTwitchId], ct),
        };
        // A failed CALL and a login that genuinely does not exist are different facts. Reporting a Helix
        // timeout as "no such user" tells the viewer their account is gone when Twitch simply did not answer.
        if (lookup.IsFailure)
        {
            string twitchUnavailable = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                    Slot = BuiltinResponseSlots.UpdateUserInfo.TwitchUnavailable,
                    NeutralFallback =
                        $"@{context.TriggeringUserChatName} Twitch did not answer just now — try again in a moment.",
                    Variables = new Dictionary<string, string>
                    {
                        ["user"] = context.TriggeringUserChatName,
                    },
                },
                ct
            );
            return Result.Success(twitchUnavailable);
        }

        TwitchUser? twitchUser = lookup.Value.FirstOrDefault();
        if (twitchUser is null)
        {
            string notFound = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                    Slot = BuiltinResponseSlots.UpdateUserInfo.NotFound,
                    NeutralFallback = $"Could not find user '{login}' on Twitch.",
                    Variables = new Dictionary<string, string> { ["user"] = login },
                },
                ct
            );
            return Result.Success(notFound);
        }

        // GetOrCreate first so a viewer nobody has seen yet still gets a row to refresh.
        Result<Application.Identity.Dtos.UserDto> refreshed = await _users.GetOrCreateAsync(
            twitchUser.Id,
            twitchUser.Login,
            twitchUser.DisplayName,
            AuthEnums.Platform.Twitch,
            ct
        );
        if (refreshed.IsFailure)
        {
            string updateFailed = await _composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                    Slot = BuiltinResponseSlots.UpdateUserInfo.UpdateFailed,
                    NeutralFallback = $"Something went wrong updating {twitchUser.DisplayName}.",
                    Variables = new Dictionary<string, string>
                    {
                        ["user"] = twitchUser.DisplayName,
                    },
                },
                ct
            );
            return Result.Success(updateFailed);
        }

        // GetOrCreate only carries the names. The avatar, offline image, broadcaster type, description and
        // the refreshed-at stamp come from the shared apply — which is the whole point of !update to a
        // viewer who just changed their picture and still sees the old one on the overlay.
        User? row = await _db.Users.FirstOrDefaultAsync(u => u.TwitchUserId == twitchUser.Id, ct);
        if (row is not null)
        {
            UserProfileHydrationService.ApplyProfile(row, twitchUser);
            await _db.SaveChangesAsync(ct);
        }

        string updated = await _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.UpdateUserInfo.Key,
                Slot = BuiltinResponseSlots.UpdateUserInfo.Updated,
                NeutralFallback = $"Updated user info for {twitchUser.DisplayName}!",
                Variables = new Dictionary<string, string> { ["user"] = twitchUser.DisplayName },
            },
            ct
        );
        return Result.Success(updated);
    }
}
