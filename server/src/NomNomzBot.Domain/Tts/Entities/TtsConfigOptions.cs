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

namespace NomNomzBot.Domain.Tts.Entities;

/// <summary>
/// The choices and limits of the TTS settings, in one place. The update DTO validates against these
/// and the options endpoint serves them, so a settings page lists exactly what the API accepts.
/// </summary>
public static class TtsConfigOptions
{
    public const int MaxCharactersLimit = 500;

    /// <summary>Seconds one viewer waits between spoken messages; 0 = no cooldown (default).</summary>
    public const int CooldownSecondsDefault = 0;

    /// <summary>Longest per-viewer cooldown a channel may set (one hour).</summary>
    public const int CooldownSecondsMax = 3600;

    public const int AzureRegionMaxLength = 50;

    public const string AzureRegionRule =
        "An Azure region is letters and digits only, for example \"westeurope\".";

    /// <summary>
    /// The trimmed region name, or null when the text is not one. The region becomes part of Microsoft's
    /// speech address, so only ASCII letters and digits may pass.
    /// </summary>
    public static string? AzureRegionName(string? value)
    {
        string name = value?.Trim() ?? string.Empty;
        bool isName =
            name.Length is > 0 and <= AzureRegionMaxLength && name.All(char.IsAsciiLetterOrDigit);
        return isName ? name : null;
    }

    public const string ProviderPattern = "^(edge|azure|elevenlabs)$";
    public const string ModePattern = "^(client_edge|byok|self_host)$";
    public const string MinPermissionPattern =
        "^(everyone|subscribers|vip|moderators|broadcaster)$";

    public static readonly IReadOnlyList<string> Providers = ["edge", "azure", "elevenlabs"];

    /// <summary>client_edge is retired (it reads as self_host), so it is accepted but never offered.</summary>
    public static readonly IReadOnlyList<string> Modes = ["self_host", "byok"];

    public static readonly IReadOnlyList<string> MinPermissions =
    [
        "everyone",
        "subscribers",
        "vip",
        "moderators",
        "broadcaster",
    ];
}
