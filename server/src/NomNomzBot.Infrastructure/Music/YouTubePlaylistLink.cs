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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Reads the playlist id out of a pasted YouTube link and says plainly why a link is refused.
/// Pure text work: no API call is made.
/// </summary>
internal static class YouTubePlaylistLink
{
    public const string NotYouTubeReason = "That link is not a YouTube link.";
    public const string NoListReason = "That YouTube link has no playlist in it.";
    public const string InvalidIdReason = "That YouTube playlist link has an invalid playlist id.";
    public const string AutoMixReason =
        "That is a YouTube auto-mix (Radio) playlist, which cannot be used as a source.";
    public const string WatchLaterReason =
        "That is the private Watch Later list, which cannot be used as a source.";

    private const string ListParameter = "list=";

    public static Result<string> TryGetPlaylistId(string text)
    {
        string normalized = ChatLinkText.Normalize(text);
        if (
            !Uri.TryCreate(normalized, UriKind.Absolute, out Uri? uri)
            || !IsYouTubeHost(uri.Host)
        )
            return Result.Failure<string>(NotYouTubeReason, "not_youtube");

        string? id = FindListId(uri.Query);
        if (id is null)
            return Result.Failure<string>(NoListReason, "no_list");
        if (id.Length == 0 || !id.All(IsIdChar))
            return Result.Failure<string>(InvalidIdReason, "invalid_id");
        if (id.StartsWith("RD", StringComparison.Ordinal))
            return Result.Failure<string>(AutoMixReason, "auto_mix");
        if (id == "WL")
            return Result.Failure<string>(WatchLaterReason, "watch_later");

        return Result.Success(id);
    }

    private static bool IsYouTubeHost(string host)
    {
        return host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase);
    }

    private static string? FindListId(string query)
    {
        string? pair = query
            .TrimStart('?')
            .Split('&')
            .FirstOrDefault(p => p.StartsWith(ListParameter, StringComparison.OrdinalIgnoreCase));
        return pair?[ListParameter.Length..];
    }

    private static bool IsIdChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '-';
    }
}
