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

using System.Diagnostics.CodeAnalysis;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Tells a GIF page (a Tenor, Giphy or Klipy web page that names a GIF) from a media file. A page is HTML, so a
/// browser cannot draw it as an image; only the page's own media address can be.
/// </summary>
internal static class GifPageAddress
{
    // The hosts of the GIF pickers that serve pages. Their media hosts (media.tenor.com, static2.klipy.com) are
    // subdomains other than www and are never pages.
    private static readonly string[] PageHosts = ["tenor.com", "giphy.com", "klipy.com"];

    private static readonly string[] MediaExtensions =
    [
        ".gif",
        ".png",
        ".webp",
        ".jpg",
        ".jpeg",
        ".avif",
    ];

    internal static bool TryParse(string? source, [NotNullWhen(true)] out Uri? page)
    {
        page = null;
        if (
            !Uri.TryCreate(source, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
        )
            return false;

        bool pageHost = PageHosts.Any(host =>
            uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("www." + host, StringComparison.OrdinalIgnoreCase)
        );
        bool mediaFile = MediaExtensions.Any(extension =>
            uri.AbsolutePath.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
        );
        if (!pageHost || mediaFile)
            return false;

        page = uri;
        return true;
    }
}
