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

using System.Text;
using System.Text.RegularExpressions;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Domain.Moderation.ChatSafety;

/// <summary>
/// Text that can get the account that says it banned: slurs, and telling a person to die. The bot never says
/// it, on any platform, and no channel can switch that off. Ordinary swearing is not in here.
/// </summary>
public static class BannableSpeech
{
    // Found anywhere, also inside a longer word and split over words ("ab cd ef").
    private static readonly string[] Anywhere =
    [
        "nigger",
        "nigga",
        "nigguh",
        "niglet",
        "faggot",
        "faggit",
        "kankerneger",
        "kankerjood",
        "kutmarokkaan",
        "killyourself",
        "killurself",
        "hangyourself",
        "heilhitler",
        "siegheil",
        "gasthejews",
        "ниггер",
        "пидорас",
    ];

    // Found only as a word of its own, because the letters also occur inside ordinary words.
    private static readonly string[] WholeWords =
    [
        "niga",
        "fag",
        "kike",
        "spic",
        "gook",
        "chink",
        "coon",
        "wetback",
        "beaner",
        "paki",
        "raghead",
        "towelhead",
        "tranny",
        "trannie",
        "shemale",
        "retarded",
        "kys",
        "neger",
        "kanake",
        "schwuchtel",
        "bougnoule",
        "frocio",
        "maricon",
        "sudaca",
        "пидор",
    ];

    // Ordinary words and names that hold a listed one.
    private static readonly Regex Innocent = Compile(
        @"(?<!\p{L})(?:snigger(?:s|ed|ing)?|niggard(?:s|ly|liness)?|maine\s+coons?)(?!\p{L})"
    );

    private static readonly Regex LongRuns = Compile(@"(.)\1{3,}");

    // "a b c": letters typed one by one.
    private static readonly Regex SpelledOut = Compile(@"(?<!\S)\S(?:\s+\S(?!\S))+");

    private static readonly Regex Spaces = Compile(@"\s+");

    private const string Gap = @"[^\p{L}\p{N}\s]{0,3}";
    private const string GapOrSpace = @"[^\p{L}\p{N}]{0,3}";
    private const string WordStart = @"(?<![\p{L}\p{N}])";
    private const string WordEnd = @"(?![\p{L}\p{N}])";

    private static readonly Regex Listed = Compile(
        string.Join(
            '|',
            $"(?:{AnyOf(Anywhere, Gap)})",
            $"{WordStart}(?:{AnyOf(Anywhere, GapOrSpace)})[sz]?{WordEnd}",
            // A short word with a number for its g is more often a name ("F46") than a slur.
            $"{WordStart}(?:{AnyOf(WholeWords, Gap).Replace("[g69q]", "[gq]")})[sz]?{WordEnd}"
        )
    );

    public static bool IsIn(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string readable = MessageNormalizer.ReadableForm(text);
        string shortened = LongRuns.Replace(readable, "$1$1$1");
        string candidate = Innocent.Replace(shortened, " ");
        return Listed.IsMatch(candidate) || Listed.IsMatch(JoinSpelledOut(candidate));
    }

    private static string JoinSpelledOut(string text) =>
        SpelledOut.Replace(text, match => Spaces.Replace(match.Value, string.Empty));

    private static string AnyOf(IEnumerable<string> words, string gap) =>
        string.Join('|', words.Select(word => Pattern(word, gap)));

    private static string Pattern(string word, string gap)
    {
        StringBuilder pattern = new();
        // The list goes through the same folding as the text, so both sides use the same letters.
        foreach (char letter in MessageNormalizer.ReadableForm(word))
        {
            if (pattern.Length > 0)
                pattern.Append(gap);
            pattern.Append(Lookalikes(letter)).Append("{1,3}");
        }

        return pattern.ToString();
    }

    /// <summary>The characters people type in place of a letter. A star hides a vowel.</summary>
    private static string Lookalikes(char letter) =>
        letter switch
        {
            'a' => "[a4@*]",
            'b' => "[b8]",
            'e' => "[e3*]",
            'g' => "[g69q]",
            'i' => "[il1!|*]",
            'l' => "[l1i|]",
            'o' => "[o0*]",
            's' => "[s5$]",
            't' => "[t7+]",
            'u' => "[uv*]",
            _ => Regex.Escape(letter.ToString()),
        };

    private static Regex Compile(string pattern) =>
        new(
            pattern,
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
        );
}
