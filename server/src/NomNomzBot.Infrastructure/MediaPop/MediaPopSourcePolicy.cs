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

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>What a link is, as far as the media pop widget may use it.</summary>
public enum MediaPopLinkKind
{
    /// <summary>Not a link the widget may show.</summary>
    Refused,

    /// <summary>A link to a picture or clip file on a GIF host the widget trusts.</summary>
    DirectFile,

    /// <summary>A Klipy page; the file it shows is read from the page itself.</summary>
    KlipyPage,
}

/// <summary>
/// Decides which links the media pop widget may show. A reward's text can reach a pipeline (a viewer types it),
/// so the list is short on purpose: HTTPS only, no credentials, no custom port, and only the file hosts of the GIF
/// providers. The same check runs on a file link read from a page.
/// </summary>
public static partial class MediaPopSourcePolicy
{
    private const int MaxUrlLength = 2048;

    private static readonly HashSet<string> FileHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "static.klipy.com",
        "static2.klipy.com",
        "media.tenor.com",
        "c.tenor.com",
        "media.giphy.com",
        "media0.giphy.com",
        "media1.giphy.com",
        "media2.giphy.com",
        "media3.giphy.com",
        "media4.giphy.com",
        "i.giphy.com",
        "cdn.7tv.app",
        "static-cdn.jtvnw.net",
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4",
        ".webm",
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".gif",
        ".webp",
        ".png",
        ".jpg",
        ".jpeg",
        ".avif",
    };

    [GeneratedRegex("^/gifs/[A-Za-z0-9_-]{1,200}/?$")]
    private static partial Regex KlipyGifPath();

    /// <summary>What the link is, or <see cref="MediaPopLinkKind.Refused"/> when the widget may not use it.</summary>
    public static MediaPopLinkKind Classify(string? raw)
    {
        if (!TryParse(raw, out Uri? uri))
            return MediaPopLinkKind.Refused;

        if (IsKlipyPageHost(uri.Host) && KlipyGifPath().IsMatch(uri.AbsolutePath))
            return MediaPopLinkKind.KlipyPage;

        return (FileHosts.Contains(uri.Host) && KindOfFile(uri) is not null) switch
        {
            true => MediaPopLinkKind.DirectFile,
            false => MediaPopLinkKind.Refused,
        };
    }

    /// <summary><c>video</c> or <c>image</c> for a file link by its extension; null when the extension is not one the widget shows.</summary>
    public static string? KindOfFile(Uri uri)
    {
        string extension = Path.GetExtension(uri.AbsolutePath);
        if (VideoExtensions.Contains(extension))
            return "video";
        return ImageExtensions.Contains(extension) ? "image" : null;
    }

    /// <summary>The trimmed link as an absolute URI when it is HTTPS, short, free of credentials and on the default port.</summary>
    public static bool TryParse(string? raw, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > MaxUrlLength)
            return false;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out Uri? parsed))
            return false;
        if (
            parsed.Scheme != Uri.UriSchemeHttps
            || parsed.UserInfo.Length > 0
            || !parsed.IsDefaultPort
        )
            return false;

        uri = parsed;
        return true;
    }

    private static bool IsKlipyPageHost(string host) =>
        host.Equals("klipy.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("www.klipy.com", StringComparison.OrdinalIgnoreCase);
}
