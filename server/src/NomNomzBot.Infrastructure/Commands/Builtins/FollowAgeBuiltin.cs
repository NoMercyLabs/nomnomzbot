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

using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!followage</c> — how long the caller has followed the channel (legacy parity, Followage.cs). Reads the
/// caller's follow record live from Helix. A follower hears the duration, a non-follower hears that they do not
/// follow, and a failed lookup gets an error line — never a fabricated duration. Every reply is its own slot,
/// rendered through <see cref="IBuiltinResponseComposer"/> so the channel can re-word it.
/// </summary>
public sealed class FollowAgeBuiltin : IBuiltinCommand
{
    private readonly ITwitchChannelsApi _channels;
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly IMentionTargetResolver _mentionTargets;
    private readonly IBuiltinResponseComposer _composer;
    private readonly TimeProvider _clock;

    public FollowAgeBuiltin(
        ITwitchChannelsApi channels,
        ITwitchUsersApi twitchUsers,
        IMentionTargetResolver mentionTargets,
        IBuiltinResponseComposer composer,
        TimeProvider clock
    )
    {
        _channels = channels;
        _twitchUsers = twitchUsers;
        _mentionTargets = mentionTargets;
        _composer = composer;
        _clock = clock;
    }

    public string BuiltinKey => BuiltinResponseSlots.FollowAge.Key;
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [CommandArgument.User(required: false)];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        // The chat id of a non-Twitch chatter means nothing to Helix: never send it there.
        if ((context.TriggeringPlatform ?? AuthEnums.Platform.Twitch) != AuthEnums.Platform.Twitch)
            return Result.Success(string.Empty);

        string? targetLogin = await TargetArgument.ResolveLoginAsync(context, _mentionTargets, ct);
        if (targetLogin is not null)
            return await ExecuteForTargetAsync(context, targetLogin, ct);

        Result<TwitchChannelFollower?> lookup = await _channels.GetChannelFollowerAsync(
            context.BroadcasterId,
            context.TriggeringUserId,
            ct
        );
        if (lookup.IsFailure)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.TwitchUnavailable,
                    "Twitch did not answer just now — try again in a moment.",
                    ct
                )
            );

        if (lookup.Value is null)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.NotFollowing,
                    "You are not following!",
                    ct
                )
            );

        string age = LegacyAgeText.FollowAge(lookup.Value.FollowedAt, _clock.GetUtcNow());
        return Result.Success(
            await ReplyAsync(
                context,
                BuiltinResponseSlots.FollowAge.Age,
                "You have been following for {age}!",
                ct,
                ("age", age)
            )
        );
    }

    /// <summary>Public data only: the target's Twitch id comes from Helix, and nothing is written for them.</summary>
    private async Task<Result<string>> ExecuteForTargetAsync(
        BuiltinCommandContext context,
        string targetLogin,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchUser>> users = await _twitchUsers.GetUsersByLoginsAsync(
            [targetLogin],
            ct
        );
        if (users.IsFailure)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.TwitchUnavailable,
                    "Twitch did not answer just now — try again in a moment.",
                    ct
                )
            );

        TwitchUser? target = users.Value.FirstOrDefault();
        if (target is null)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.UserNotFound,
                    $"@{context.TriggeringUserChatName} Twitch has no user called {targetLogin}.",
                    ct,
                    ("target", targetLogin)
                )
            );

        Result<TwitchChannelFollower?> lookup = await _channels.GetChannelFollowerAsync(
            context.BroadcasterId,
            target.Id,
            ct
        );
        if (lookup.IsFailure)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.TwitchUnavailable,
                    "Twitch did not answer just now — try again in a moment.",
                    ct
                )
            );

        if (lookup.Value is null)
            return Result.Success(
                await ReplyAsync(
                    context,
                    BuiltinResponseSlots.FollowAge.NotFollowingOther,
                    $"{target.DisplayName} is not following!",
                    ct,
                    ("target", target.DisplayName)
                )
            );

        string age = LegacyAgeText.FollowAge(lookup.Value.FollowedAt, _clock.GetUtcNow());
        return Result.Success(
            await ReplyAsync(
                context,
                BuiltinResponseSlots.FollowAge.AgeOther,
                "{target} has been following for {age}!",
                ct,
                ("target", target.DisplayName),
                ("age", age)
            )
        );
    }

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
                BuiltinKey = BuiltinKey,
                Slot = slot,
                NeutralFallback = neutralFallback,
                Variables = variables,
            },
            ct
        );
    }
}
