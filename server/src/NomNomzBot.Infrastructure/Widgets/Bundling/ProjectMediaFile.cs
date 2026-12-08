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

using System.Text.Json;
using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.Widgets.Bundling;

/// <summary>
/// An image, sound or font in a widget project. The project holds one line, <c>nnz-asset:&lt;link&gt;</c>, that points at the
/// channel's media store, so a version never carries the bytes. <c>import qr from './assets/qr.png'</c> gives the link.
/// The editor preview reads the same line (<c>dashboard/src/components/code-editor/media-file.ts</c>).
/// </summary>
internal static partial class ProjectMediaFile
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".gif",
        ".webp",
        ".svg",
        ".mp3",
        ".ogg",
        ".wav",
        ".woff2",
        ".woff",
        ".ttf",
        ".otf",
    };

    [GeneratedRegex(
        @"\Annz-asset:(?<link>/api/v1/assets/file/[0-9a-fA-F-]{36}/[A-Za-z0-9_-]{1,50})\s*\z"
    )]
    private static partial Regex Pointer();

    public static bool IsMedia(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>The link to the stored file, or null when the content holds none.</summary>
    public static string? Link(string content)
    {
        Match pointer = Pointer().Match(content);
        return pointer.Success ? pointer.Groups["link"].Value : null;
    }

    /// <summary>The module an import of the file reads.</summary>
    public static string ToModule(string link) =>
        $"export default {JsonSerializer.Serialize(link)};";

    /// <summary>The script that lists the project's files by path; the overlay SDK reads it.</summary>
    public static string ListScript(IReadOnlyDictionary<string, string> links) =>
        $"window.WIDGET_ASSETS={JsonSerializer.Serialize(links)};";
}
