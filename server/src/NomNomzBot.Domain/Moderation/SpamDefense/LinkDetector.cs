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

using System.Text.RegularExpressions;

namespace NomNomzBot.Domain.Moderation.SpamDefense;

/// <summary>A link found in a message: the text as matched, and its lower-case host without port or user info.</summary>
public sealed record DetectedLink(string Text, string Host);

/// <summary>
/// Finds links in chat, written with a scheme (<c>https://x.y/z</c>) or without one (<c>example.com/x</c>,
/// <c>sub.example.co.uk</c>, <c>www.example.com</c>).
///
/// <para>The text is read through <see cref="MessageNormalizer.ReadableForm"/> first, so a fullwidth
/// <c>ｅｘａｍｐｌｅ．ｃｏｍ</c>, a Cyrillic letter or a zero-width space inside the name cannot hide a link.</para>
///
/// <para><b>Why a known-TLD list and not "anything.with.a.dot".</b> A dot between two words is ordinary
/// typing: <c>end.of</c>, <c>v1.2</c>, <c>3.5</c>, <c>e.g.</c>. A bare domain is only a link when its last
/// label is a real top-level domain, so those pass and <c>example.com</c> does not. The one cost is the
/// handful of real TLDs that are also short English words (<c>is</c>, <c>it</c>, <c>so</c>, <c>no</c> ...):
/// <c>ok.so</c> is a typo far more often than a site, so for those a bare two-label form is only a link
/// when it carries a path or port, or starts with <c>www.</c>.</para>
/// </summary>
public static class LinkDetector
{
    /// <summary>Generic and commonly abused TLDs. Deliberately not the full registry: words such as "world" or "best" are TLDs and ordinary English.</summary>
    private static readonly string[] GenericTlds =
    [
        "com",
        "net",
        "org",
        "edu",
        "gov",
        "mil",
        "int",
        "info",
        "biz",
        "pro",
        "mobi",
        "name",
        "xyz",
        "top",
        "site",
        "online",
        "shop",
        "store",
        "live",
        "app",
        "dev",
        "page",
        "link",
        "click",
        "club",
        "fun",
        "icu",
        "vip",
        "work",
        "tech",
        "cloud",
        "ai",
        "bot",
        "chat",
        "stream",
        "games",
        "game",
        "win",
        "bet",
        "casino",
        "porn",
        "xxx",
        "sex",
        "blog",
    ];

    /// <summary>ISO 3166 country-code TLDs.</summary>
    private static readonly string[] CountryTlds =
    [
        "ac",
        "ad",
        "ae",
        "af",
        "ag",
        "al",
        "am",
        "ao",
        "aq",
        "ar",
        "as",
        "at",
        "au",
        "aw",
        "ax",
        "az",
        "ba",
        "bb",
        "bd",
        "be",
        "bf",
        "bg",
        "bh",
        "bi",
        "bj",
        "bm",
        "bn",
        "bo",
        "br",
        "bs",
        "bt",
        "bw",
        "by",
        "bz",
        "ca",
        "cc",
        "cd",
        "cf",
        "cg",
        "ch",
        "ci",
        "ck",
        "cl",
        "cm",
        "cn",
        "co",
        "cr",
        "cu",
        "cv",
        "cw",
        "cx",
        "cy",
        "cz",
        "de",
        "dj",
        "dk",
        "dm",
        "do",
        "dz",
        "ec",
        "ee",
        "eg",
        "es",
        "et",
        "eu",
        "fi",
        "fj",
        "fk",
        "fm",
        "fo",
        "fr",
        "ga",
        "gd",
        "ge",
        "gf",
        "gg",
        "gh",
        "gi",
        "gl",
        "gm",
        "gn",
        "gp",
        "gq",
        "gr",
        "gs",
        "gt",
        "gu",
        "gw",
        "gy",
        "hk",
        "hm",
        "hn",
        "hr",
        "ht",
        "hu",
        "id",
        "ie",
        "il",
        "im",
        "in",
        "io",
        "iq",
        "ir",
        "is",
        "it",
        "je",
        "jm",
        "jo",
        "jp",
        "ke",
        "kg",
        "kh",
        "ki",
        "km",
        "kn",
        "kp",
        "kr",
        "kw",
        "ky",
        "kz",
        "la",
        "lb",
        "lc",
        "li",
        "lk",
        "lr",
        "ls",
        "lt",
        "lu",
        "lv",
        "ly",
        "ma",
        "mc",
        "md",
        "me",
        "mg",
        "mh",
        "mk",
        "ml",
        "mm",
        "mn",
        "mo",
        "mp",
        "mq",
        "mr",
        "ms",
        "mt",
        "mu",
        "mv",
        "mw",
        "mx",
        "my",
        "mz",
        "na",
        "nc",
        "ne",
        "nf",
        "ng",
        "ni",
        "nl",
        "no",
        "np",
        "nr",
        "nu",
        "nz",
        "om",
        "pa",
        "pe",
        "pf",
        "pg",
        "ph",
        "pk",
        "pl",
        "pm",
        "pn",
        "pr",
        "ps",
        "pt",
        "pw",
        "py",
        "qa",
        "re",
        "ro",
        "rs",
        "ru",
        "rw",
        "sa",
        "sb",
        "sc",
        "sd",
        "se",
        "sg",
        "sh",
        "si",
        "sk",
        "sl",
        "sm",
        "sn",
        "so",
        "sr",
        "ss",
        "st",
        "su",
        "sv",
        "sx",
        "sy",
        "sz",
        "tc",
        "td",
        "tf",
        "tg",
        "th",
        "tj",
        "tk",
        "tl",
        "tm",
        "tn",
        "to",
        "tr",
        "tt",
        "tv",
        "tw",
        "tz",
        "ua",
        "ug",
        "uk",
        "us",
        "uy",
        "uz",
        "va",
        "vc",
        "ve",
        "vg",
        "vi",
        "vn",
        "vu",
        "wf",
        "ws",
        "ye",
        "yt",
        "za",
        "zm",
        "zw",
    ];

    /// <summary>TLDs that are also everyday two-letter words; see the type remarks.</summary>
    private static readonly HashSet<string> AmbiguousTlds =
    [
        "am",
        "as",
        "at",
        "be",
        "by",
        "do",
        "id",
        "in",
        "is",
        "it",
        "la",
        "ma",
        "me",
        "my",
        "no",
        "pa",
        "re",
        "so",
        "to",
        "us",
    ];

    /// <summary>
    /// Technology names written like a domain. Said bare ("i use asp.net") they are words; with a scheme
    /// or a path they are links again.
    /// </summary>
    private static readonly HashSet<string> TechNames =
    [
        "asp.net",
        "node.js",
        "vue.js",
        "next.js",
        "nuxt.js",
        "socket.io",
        "three.js",
        "d3.js",
    ];

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    private static readonly Regex LinkPattern = Warmed(BuildPattern(MatchTimeout));

    /// <summary>Every link in <paramref name="text"/>, in order. Never null.</summary>
    public static IReadOnlyList<DetectedLink> Find(string? text) => Find(text, LinkPattern);

    /// <summary>The seam that lets a test hand in a pattern with a tiny timeout.</summary>
    internal static IReadOnlyList<DetectedLink> Find(string? text, Regex pattern)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        string readable = MessageNormalizer.ReadableForm(text);
        try
        {
            return FindWith(readable, pattern);
        }
        catch (RegexMatchTimeoutException)
        {
            return FindWhenMatchingTimedOut(readable);
        }
    }

    /// <summary>
    /// A spam filter must not fail open: a timeout reported as "no link" would let the message through.
    /// So the scheme URLs are read by a cheap token scan, and when that finds none the whole message is
    /// reported as one link with an empty host ("a link we could not read"). Every caller treats an empty
    /// host as not allow-listed, so the message goes to the rule instead of passing or throwing.
    /// </summary>
    private static List<DetectedLink> FindWhenMatchingTimedOut(string readable)
    {
        List<DetectedLink> links = [];
        foreach (string token in readable.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (
                token.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            )
                links.Add(FromSchemeUrl(token));
        }

        return links.Count > 0 ? links : [new DetectedLink(readable, string.Empty)];
    }

    private static List<DetectedLink> FindWith(string readable, Regex pattern)
    {
        List<DetectedLink> links = [];
        foreach (Match match in pattern.Matches(readable))
        {
            DetectedLink? link = match.Groups["scheme"].Success switch
            {
                true => FromSchemeUrl(match.Value),
                false => FromBareDomain(match),
            };
            if (link is not null)
                links.Add(link);
        }

        return links;
    }

    private static DetectedLink FromSchemeUrl(string url)
    {
        string afterScheme = url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..];
        int end = afterScheme.IndexOfAny(['/', '?', '#']);
        string authority = end < 0 ? afterScheme : afterScheme[..end];

        // `http://good.com@evil.com/` is evil.com: everything before the last '@' is user info.
        authority = authority[(authority.LastIndexOf('@') + 1)..];
        int colon = authority.LastIndexOf(':');
        if (colon >= 0 && authority[(colon + 1)..].All(char.IsAsciiDigit))
            authority = authority[..colon];

        return new DetectedLink(url, authority.TrimEnd('.'));
    }

    private static DetectedLink? FromBareDomain(Match match)
    {
        string host = match.Groups["host"].Value;
        bool hasTail = match.Groups["tail"].Length > 0;
        string[] labels = host.Split('.');
        bool ambiguous = AmbiguousTlds.Contains(labels[^1]);

        if (ambiguous && labels.Length == 2 && !hasTail)
            return null;

        if (!hasTail && TechNames.Contains(host))
            return null;

        return new DetectedLink(match.Value, host);
    }

    /// <summary>
    /// Runs the pattern once so the JIT cost of the large compiled regex is paid here, not by the first chat
    /// message after a restart, where it counts against the match timeout.
    /// </summary>
    private static Regex Warmed(Regex pattern)
    {
        try
        {
            _ = pattern.IsMatch(
                "warm up https://shop.example.com/x and www.example.co.uk:80/a?b#c"
            );
        }
        catch (RegexMatchTimeoutException)
        {
            // Best effort: Find has its own timeout handling.
        }

        return pattern;
    }

    private static Regex BuildPattern(TimeSpan timeout)
    {
        string tlds = string.Join('|', GenericTlds.Concat(CountryTlds).Distinct());
        string label = @"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?";

        // Not preceded by a word character, '@' (an e-mail address is not a link), '.', '/' or '-', so the
        // match starts at the real beginning of a token.
        return new Regex(
            @"(?<![a-z0-9@._/-])(?:(?<scheme>https?://)\S+|"
                + $@"(?<host>(?:{label}\.)+(?:{tlds}|xn--[a-z0-9-]+))"
                + @"(?![a-z0-9@-])(?<tail>(?::\d{1,5})?(?:[/?#]\S*)?))",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            timeout
        );
    }
}
