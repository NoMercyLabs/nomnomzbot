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

using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Commands.Builtin.Personality;

/// <summary>Words the role a refused command needs, in the channel's language, for the permission replies.</summary>
public static class PermissionRoleText
{
    /// <summary>The <c>{prefix}</c>, <c>{command}</c> and <c>{role}</c> variables of the permission replies.</summary>
    public static IReadOnlyDictionary<string, string> Variables(
        string prefix,
        string commandName,
        int minPermissionLevel,
        string? language
    ) =>
        new Dictionary<string, string>
        {
            ["prefix"] = prefix,
            ["command"] = commandName,
            ["role"] = For(minPermissionLevel, language),
        };

    /// <summary>The highest role <paramref name="levelValue"/> clears, as a word; English when the language has none.</summary>
    public static string For(int levelValue, string? language)
    {
        PermissionLevel level = AuthorizationLadder.FromLevelValue(levelValue);
        return ToneTemplateCatalog.LanguageCode(language) switch
        {
            "nl" => Dutch(level),
            _ => English(level),
        };
    }

    private static string English(PermissionLevel level) =>
        level switch
        {
            PermissionLevel.Subscriber => "Twitch subscriber",
            PermissionLevel.Vip => "VIP",
            PermissionLevel.Artist => "artist",
            PermissionLevel.Moderator => "moderator",
            PermissionLevel.LeadModerator => "lead moderator",
            PermissionLevel.Editor => "editor",
            PermissionLevel.Broadcaster => "broadcaster",
            _ => "everyone",
        };

    private static string Dutch(PermissionLevel level) =>
        level switch
        {
            PermissionLevel.Subscriber => "abonnee",
            PermissionLevel.Vip => "VIP",
            PermissionLevel.Artist => "artiest",
            PermissionLevel.Moderator => "moderator",
            PermissionLevel.LeadModerator => "hoofdmoderator",
            PermissionLevel.Editor => "editor",
            PermissionLevel.Broadcaster => "streamer",
            _ => "iedereen",
        };
}
