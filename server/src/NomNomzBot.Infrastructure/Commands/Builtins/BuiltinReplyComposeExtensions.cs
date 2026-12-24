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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// One call per reply for a built-in that speaks through <see cref="IBuiltinResponseComposer"/>: it fills the
/// broadcaster and personality from the invocation context, so the built-in names only its reply group, slot,
/// neutral wording and variables.
/// </summary>
internal static class BuiltinReplyComposeExtensions
{
    public static Task<string> ComposeAsync(
        this IBuiltinResponseComposer composer,
        BuiltinCommandContext context,
        string builtinKey,
        string slot,
        string neutralFallback,
        IReadOnlyDictionary<string, string>? variables = null,
        CancellationToken ct = default
    ) =>
        composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = builtinKey,
                Slot = slot,
                NeutralFallback = neutralFallback,
                Variables = variables,
            },
            ct
        );

    /// <summary>
    /// The "this needs a moderator" line of a built-in that checks the caller itself — the
    /// <c>system/permissiondenied</c> slot. The use counts as refused, so it starts no cooldown.
    /// </summary>
    public static Task<string> ComposePermissionDeniedAsync(
        this IBuiltinResponseComposer composer,
        BuiltinCommandContext context,
        string builtinKey,
        CancellationToken ct = default
    ) =>
        composer.ComposeAsync(
            context.AsRefused(),
            BuiltinResponseSlots.SystemReplies.Key,
            BuiltinResponseSlots.SystemReplies.PermissionDenied,
            "{prefix}{command} needs {role}.",
            PermissionRoleText.Variables(
                context.CommandPrefix,
                builtinKey,
                PermissionLevel.Moderator.ToLevelValue(),
                context.Language
            ),
            ct
        );
}
