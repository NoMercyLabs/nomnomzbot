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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// Shared plumbing for <c>!lurk</c>/<c>!unlurk</c> (legacy parity, S068a): get-or-create the caller's
/// viewer row, flip <see cref="User.IsLurking"/>, persist it, and confirm in the channel's personality tone
/// via <see cref="IBuiltinResponseComposer"/>. There is no separate "session" table — the flag lives directly
/// on the existing per-viewer <see cref="User"/> row, the same place <see cref="UpdateUserInfoBuiltin"/>
/// writes its refreshed profile fields.
/// </summary>
public abstract class LurkBuiltinBase : IBuiltinCommand
{
    private readonly IUserService _users;
    private readonly IApplicationDbContext _db;
    private readonly IUserIdentityService _identities;
    private readonly IBuiltinResponseComposer _composer;
    private readonly bool _lurking;

    protected LurkBuiltinBase(
        IUserService users,
        IApplicationDbContext db,
        IUserIdentityService identities,
        IBuiltinResponseComposer composer,
        bool lurking
    )
    {
        _users = users;
        _db = db;
        _identities = identities;
        _composer = composer;
        _lurking = lurking;
    }

    public abstract string BuiltinKey { get; }
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        Result<UserDto> caller = await _users.GetOrCreateAsync(
            context.TriggeringUserId,
            context.TriggeringUserLogin,
            context.TriggeringUserDisplayName,
            provider: context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
            cancellationToken: ct
        );
        if (caller.IsFailure)
            return Result.Success(
                await _composer.ComposeAsync(
                    new()
                    {
                        BroadcasterId = context.BroadcasterId,
                        Personality = context.Personality,
                        BuiltinKey = BuiltinResponseSlots.Lurk.Key,
                        Slot = BuiltinResponseSlots.Lurk.AccountUnresolved,
                        NeutralFallback =
                            $"@{context.TriggeringUserChatName} your account could not be resolved.",
                        Variables = new Dictionary<string, string>
                        {
                            ["user"] = context.TriggeringUserChatName,
                        },
                    },
                    ct
                )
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
        if (row is not null)
        {
            row.IsLurking = _lurking;
            await _db.SaveChangesAsync(ct);
        }

        string reply = await _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Lurk.Key,
                Slot = _lurking switch
                {
                    true => BuiltinResponseSlots.Lurk.Lurking,
                    false => BuiltinResponseSlots.Lurk.NotLurking,
                },
                NeutralFallback = _lurking switch
                {
                    true => $"@{context.TriggeringUserChatName} is now lurking. Enjoy the stream!",
                    false =>
                        $"@{context.TriggeringUserChatName} is no longer lurking. Welcome back!",
                },
                Variables = new Dictionary<string, string>
                {
                    ["user"] = context.TriggeringUserChatName,
                },
            },
            ct
        );
        return Result.Success(reply);
    }
}

/// <summary>Chat builtin <c>!lurk</c> — marks the caller as lurking.</summary>
public sealed class LurkBuiltin : LurkBuiltinBase
{
    public LurkBuiltin(
        IUserService users,
        IApplicationDbContext db,
        IUserIdentityService identities,
        IBuiltinResponseComposer composer
    )
        : base(users, db, identities, composer, lurking: true) { }

    public override string BuiltinKey => "lurk";
}

/// <summary>Chat builtin <c>!unlurk</c> — clears the caller's lurking flag.</summary>
public sealed class UnlurkBuiltin : LurkBuiltinBase
{
    public UnlurkBuiltin(
        IUserService users,
        IApplicationDbContext db,
        IUserIdentityService identities,
        IBuiltinResponseComposer composer
    )
        : base(users, db, identities, composer, lurking: false) { }

    public override string BuiltinKey => "unlurk";
}
