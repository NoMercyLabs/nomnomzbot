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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Analytics;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// Shared plumbing for <c>!lurk</c>/<c>!unlurk</c> (legacy parity, S068a): get-or-create the caller's profile in
/// this channel, set <see cref="ViewerProfile.IsLurking"/>, persist it, and confirm in the channel's personality
/// tone via <see cref="IBuiltinResponseComposer"/>. The caller's state in every other channel stays as it is.
/// </summary>
public abstract class LurkBuiltinBase(
    ViewerResolver viewers,
    IApplicationDbContext db,
    IBuiltinResponseComposer composer,
    bool lurking
) : IBuiltinCommand
{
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
        ViewerProfile? profile = await viewers.ResolveAsync(
            context.BroadcasterId,
            context.TriggeringPlatform ?? AuthEnums.Platform.Twitch,
            context.TriggeringUserId,
            context.TriggeringUserLogin,
            context.TriggeringUserDisplayName,
            ct
        );
        if (profile is null)
            return Result.Success(
                await composer.ComposeAsync(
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

        profile.IsLurking = lurking;
        await db.SaveChangesAsync(ct);

        string reply = await composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Lurk.Key,
                Slot = lurking switch
                {
                    true => BuiltinResponseSlots.Lurk.Lurking,
                    false => BuiltinResponseSlots.Lurk.NotLurking,
                },
                NeutralFallback = lurking switch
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

/// <summary>Chat builtin <c>!lurk</c> — marks the caller as lurking in this channel.</summary>
public sealed class LurkBuiltin(
    ViewerResolver viewers,
    IApplicationDbContext db,
    IBuiltinResponseComposer composer
) : LurkBuiltinBase(viewers, db, composer, lurking: true)
{
    public override string BuiltinKey => "lurk";
}

/// <summary>Chat builtin <c>!unlurk</c> — clears the caller's lurking state in this channel.</summary>
public sealed class UnlurkBuiltin(
    ViewerResolver viewers,
    IApplicationDbContext db,
    IBuiltinResponseComposer composer
) : LurkBuiltinBase(viewers, db, composer, lurking: false)
{
    public override string BuiltinKey => "unlurk";
}
