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

using System.Globalization;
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
using NomNomzBot.Infrastructure.Identity.Jobs;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!accountage</c> — how long the caller's Twitch account has existed (legacy parity, S068a). Reads
/// the already-hydrated <see cref="User.AccountCreatedAt"/> (set once from Helix Get Users <c>created_at</c>
/// by <see cref="UserProfileHydrationService"/>/login, per-viewer-data §D2); a row that was never hydrated
/// falls back to one live Helix lookup and persists it, the same on-demand-refresh shape
/// <see cref="UpdateUserInfoBuiltin"/> already uses. Every reply (the age and each error case) is
/// its own slot, rendered through <see cref="IBuiltinResponseComposer"/> so the channel can re-word it.
/// </summary>
public sealed class AccountAgeBuiltin : IBuiltinCommand
{
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IUserService _users;
    private readonly IApplicationDbContext _db;
    private readonly IUserIdentityService _identities;
    private readonly IMentionTargetResolver _mentionTargets;
    private readonly IBuiltinResponseComposer _composer;
    private readonly TimeProvider _clock;

    public AccountAgeBuiltin(
        ITwitchUsersApi twitchUsers,
        IUserService users,
        IApplicationDbContext db,
        IUserIdentityService identities,
        IMentionTargetResolver mentionTargets,
        IBuiltinResponseComposer composer,
        TimeProvider clock
    )
    {
        _twitchUsers = twitchUsers;
        _users = users;
        _db = db;
        _identities = identities;
        _mentionTargets = mentionTargets;
        _composer = composer;
        _clock = clock;
    }

    public string BuiltinKey => "accountage";
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [CommandArgument.User(required: false)];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string? targetLogin = await TargetArgument.ResolveLoginAsync(context, _mentionTargets, ct);
        if (targetLogin is not null)
            return await ExecuteForTargetAsync(context, targetLogin, ct);

        await _users.GetOrCreateAsync(
            context.TriggeringUserId,
            context.TriggeringUserLogin,
            context.TriggeringUserDisplayName,
            provider: context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
            cancellationToken: ct
        );

        Result<Guid> callerId = await _identities.ResolveUserAsync(
            context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
            context.TriggeringUserId,
            getOrCreate: false,
            ct
        );
        User? row = callerId.IsSuccess switch
        {
            true => await _db.Users.FirstOrDefaultAsync(u => u.Id == callerId.Value, ct),
            false => null,
        };
        if (row is null)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.AccountAge.AccountUnresolved,
                    $"@{context.TriggeringUserChatName} your account could not be resolved.",
                    ct
                )
            );

        // The chat id of a non-Twitch chatter means nothing to Helix: never send it there.
        bool isTwitchChatter =
            (context.TriggeringPlatform ?? AuthEnums.Platform.Twitch) == AuthEnums.Platform.Twitch;
        if (row.AccountCreatedAt is null && isTwitchChatter)
        {
            Result<IReadOnlyList<TwitchUser>> lookup = await _twitchUsers.GetUsersByIdsAsync(
                [context.TriggeringUserId],
                ct
            );
            if (lookup.IsFailure)
                return Result.Success(
                    await ReplyAsync(
                        context,
                        BuiltinResponseSlots.AccountAge.TwitchUnavailable,
                        $"@{context.TriggeringUserChatName} Twitch did not answer just now — try again in a moment.",
                        ct
                    )
                );

            TwitchUser? twitchUser = lookup.Value.FirstOrDefault();
            if (twitchUser is null)
                return Result.Success(
                    await ReplyAsync(
                        context,
                        BuiltinResponseSlots.AccountAge.NotFound,
                        $"@{context.TriggeringUserChatName} could not find your account on Twitch.",
                        ct
                    )
                );

            UserProfileHydrationService.ApplyProfile(row, twitchUser);
            await _db.SaveChangesAsync(ct);
        }

        if (row.AccountCreatedAt is null)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.AccountAge.Undetermined,
                    $"@{context.TriggeringUserChatName} your account age could not be determined.",
                    ct
                )
            );

        DateTime createdAt = row.AccountCreatedAt.Value;
        string age = LegacyAgeText.AccountAge(
            new DateTimeOffset(DateTime.SpecifyKind(createdAt, DateTimeKind.Utc)),
            _clock.GetUtcNow()
        );
        string reply = await ReplyAsync(
            context,
            BuiltinResponseSlots.AccountAge.Age,
            "Your account was created on {date} ({age} ago).",
            ct,
            ("date", createdAt.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)),
            ("age", age)
        );
        return Result.Success(reply);
    }

    /// <summary>
    /// Public data only and read-only: a local row is used when it already holds the date, otherwise one Helix
    /// lookup by login answers. No row is created or changed for someone who never chatted here.
    /// </summary>
    private async Task<Result<string>> ExecuteForTargetAsync(
        BuiltinCommandContext context,
        string targetLogin,
        CancellationToken ct
    )
    {
        var local = await _db
            .Users.AsNoTracking()
            .Where(u => u.Username == targetLogin && u.AccountCreatedAt != null)
            .Select(u => new { u.DisplayName, u.AccountCreatedAt })
            .FirstOrDefaultAsync(ct);

        string displayName;
        DateTimeOffset createdAt;
        if (local is not null)
        {
            displayName = local.DisplayName;
            createdAt = new(DateTime.SpecifyKind(local.AccountCreatedAt!.Value, DateTimeKind.Utc));
        }
        else
        {
            Result<IReadOnlyList<TwitchUser>> lookup = await _twitchUsers.GetUsersByLoginsAsync(
                [targetLogin],
                ct
            );
            if (lookup.IsFailure)
                return Result.Success(
                    await ReplyAsync(
                        context,
                        BuiltinResponseSlots.AccountAge.TwitchUnavailable,
                        $"@{context.TriggeringUserChatName} Twitch did not answer just now — try again in a moment.",
                        ct
                    )
                );

            TwitchUser? twitchUser = lookup.Value.FirstOrDefault();
            if (twitchUser is null)
                return Result.Success(
                    await ReplyAsync(
                        context,
                        BuiltinResponseSlots.AccountAge.UserNotFound,
                        $"@{context.TriggeringUserChatName} Twitch has no user called {targetLogin}.",
                        ct,
                        ("target", targetLogin)
                    )
                );

            displayName = twitchUser.DisplayName;
            createdAt = twitchUser.CreatedAt;
        }

        return Result.Success(
            await ReplyAsync(
                context,
                BuiltinResponseSlots.AccountAge.AgeOther,
                "{target}'s account was created on {date} ({age} ago).",
                ct,
                ("target", displayName),
                (
                    "date",
                    createdAt.UtcDateTime.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
                ),
                ("age", LegacyAgeText.AccountAge(createdAt, _clock.GetUtcNow()))
            )
        );
    }

    /// <summary>Composes one reply slot; {user} is always the caller, extra adds the rest.</summary>
    private Task<string> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string neutralFallback,
        CancellationToken ct,
        params (string Name, string Value)[] extra
    )
    {
        Dictionary<string, string> variables = new() { ["user"] = context.TriggeringUserChatName };
        foreach ((string name, string value) in extra)
            variables[name] = value;

        return _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.AccountAge.Key,
                Slot = slot,
                NeutralFallback = neutralFallback,
                Variables = variables,
            },
            ct
        );
    }
}
