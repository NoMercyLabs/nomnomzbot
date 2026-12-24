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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The rules one channel puts on a built-in: its switch, role floor and cooldowns, over the catalogue's own.
/// Every way to reach the command (chat, whisper) reads them here.
/// </summary>
internal sealed record BuiltinChannelRules(
    bool IsDisabled,
    int MinPermissionLevel,
    int CooldownSeconds,
    int UserCooldownSeconds
)
{
    /// <summary>
    /// A reserved built-in ignores every channel setting. An always-on one cannot be switched off but keeps the
    /// channel's floor and cooldowns.
    /// </summary>
    public static BuiltinChannelRules For(
        ChannelContext channel,
        string builtinKey,
        IBuiltinCommand builtin
    ) =>
        builtin.IsReserved switch
        {
            true => new(
                IsDisabled: false,
                builtin.DefaultMinPermissionLevel,
                builtin.DefaultCooldownSeconds,
                builtin.DefaultUserCooldownSeconds
            ),
            false => new(
                IsDisabled: !builtin.IsAlwaysOn && channel.DisabledBuiltins.ContainsKey(builtinKey),
                channel.BuiltinMinPermissionLevel(builtinKey, builtin.DefaultMinPermissionLevel),
                channel.BuiltinCooldownSeconds(builtinKey, builtin.DefaultCooldownSeconds),
                channel.BuiltinUserCooldownSeconds(builtinKey, builtin.DefaultUserCooldownSeconds)
            ),
        };
}
