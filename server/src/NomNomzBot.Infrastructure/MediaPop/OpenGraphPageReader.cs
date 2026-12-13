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

using System.Net;
using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>
/// Reads the file a share page shows from its Open Graph tags, the same tags a chat app reads to build a link
/// preview. A clip tag (<c>og:video:secure_url</c>, then <c>og:video</c>) wins over a picture tag (<c>og:image</c>).
/// </summary>
public static partial class OpenGraphPageReader
{
    private static readonly string[] VideoProperties =
    [
        "og:video:secure_url",
        "og:video:url",
        "og:video",
    ];

    [GeneratedRegex("<meta\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTag();

    [GeneratedRegex("\\b(?:property|name)\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PropertyAttribute();

    [GeneratedRegex("\\bcontent\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ContentAttribute();

    /// <summary>The link of the clip the page shows, else of its animated picture, else of its first picture; null when it names none.</summary>
    public static string? FileLinkOf(string html)
    {
        List<(string Property, string Content)> tags = [.. TagsOf(html)];

        foreach (string property in VideoProperties)
        {
            string? video = tags.FirstOrDefault(t => t.Property == property).Content;
            if (!string.IsNullOrWhiteSpace(video))
                return video;
        }

        List<string> images = [.. tags.Where(t => t.Property == "og:image").Select(t => t.Content)];
        return images.FirstOrDefault(i => i.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            ?? images.FirstOrDefault();
    }

    private static IEnumerable<(string Property, string Content)> TagsOf(string html)
    {
        foreach (Match tag in MetaTag().Matches(html))
        {
            Match property = PropertyAttribute().Match(tag.Value);
            Match content = ContentAttribute().Match(tag.Value);
            if (property.Success && content.Success)
                yield return (
                    property.Groups[1].Value.ToLowerInvariant(),
                    WebUtility.HtmlDecode(content.Groups[1].Value)
                );
        }
    }
}
