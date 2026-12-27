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
using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>
/// Removes cheermotes ("Cheer100", "uni1") from a Twitch cheer message before it becomes a template variable, so
/// a pipeline that speaks <c>{message}</c> never reads them aloud. A normal word that ends in a number ("PS5")
/// stays: only a prefix Twitch offers everywhere, or a channel's own prefix that pays the rest of the cheer, goes.
/// </summary>
internal static partial class CheermoteText
{
    /// <summary>The cheermote prefixes every Twitch channel has (Helix Get Cheermotes without a channel).</summary>
    private static readonly HashSet<string> GlobalPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "4Head",
        "Anon",
        "bday",
        "BibleThump",
        "BitBoss",
        "Charity",
        "Cheer",
        "cheerwhal",
        "Corgo",
        "DansGame",
        "DoodleCheer",
        "EleGiggle",
        "FailFish",
        "FrankerZ",
        "HeyGuys",
        "HolidayCheer",
        "Kappa",
        "Kreygasm",
        "MrDestructoid",
        "Muxy",
        "NotLikeThis",
        "Party",
        "PJSalt",
        "Pride",
        "RIPCheer",
        "Scoops",
        "SeemsGood",
        "Shamrock",
        "ShowLove",
        "Streamlabs",
        "SwiftRage",
        "TriHard",
        "uni",
        "VoHiYo",
    };

    [GeneratedRegex(@"(?<!\S)(?<prefix>[A-Za-z0-9]*[A-Za-z])(?<bits>[1-9][0-9]{0,6})(?!\S)")]
    private static partial Regex CheermotePattern();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex RepeatedSpaces();

    /// <param name="message">The cheer message as Twitch sent it.</param>
    /// <param name="bits">The bits of the whole cheer: Twitch adds up every cheermote of the message.</param>
    public static string Strip(string message, int bits)
    {
        string? channelPrefix = ChannelPrefix(message, bits);
        string text = CheermotePattern()
            .Replace(
                message,
                match => IsCheermote(match, channelPrefix) ? string.Empty : match.Value
            );
        return RepeatedSpaces().Replace(text, " ").Trim();
    }

    private static bool IsCheermote(Match match, string? channelPrefix) =>
        IsGlobal(match)
        || PrefixOf(match).Equals(channelPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The channel's own prefix: the one whose numbers add up to the bits no global cheermote paid.</summary>
    private static string? ChannelPrefix(string message, int bits)
    {
        List<Match> words = [.. CheermotePattern().Matches(message).Cast<Match>()];
        int unpaid = bits - words.Where(IsGlobal).Sum(BitsOf);
        if (unpaid <= 0)
            return null;

        return words
            .Where(word => !IsGlobal(word))
            .GroupBy(PrefixOf, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Sum(BitsOf) == unpaid)
            ?.Key;
    }

    private static bool IsGlobal(Match match) => GlobalPrefixes.Contains(PrefixOf(match));

    private static string PrefixOf(Match match) => match.Groups["prefix"].Value;

    private static int BitsOf(Match match) =>
        int.Parse(match.Groups["bits"].ValueSpan, CultureInfo.InvariantCulture);
}
