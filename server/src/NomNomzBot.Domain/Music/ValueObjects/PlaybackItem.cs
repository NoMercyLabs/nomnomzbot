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

namespace NomNomzBot.Domain.Music.ValueObjects;

/// <summary>One queued song, in the one shape both engines share.</summary>
/// <param name="Id">Queue row id. Unique per row; the director removes by this id only.</param>
/// <param name="OwnerKey">The fair-queue owner (the requester).</param>
/// <param name="Engine">The engine that plays this item.</param>
/// <param name="Uri">The track id or URI on that engine.</param>
/// <param name="RequesterPlatform">The platform the requester asked on; null when unknown.</param>
public sealed record PlaybackItem(
    string Id,
    string OwnerKey,
    EngineKind Engine,
    string Uri,
    string Title,
    IReadOnlyList<string> Artists,
    string? AlbumArtUrl,
    int DurationMs,
    string? RequestedBy,
    Guid? RequesterUserId = null,
    string? RequesterPlatform = null
)
{
    /// <summary>The row id of a request: its code, or the track and the requester for a row without one.</summary>
    public static string RowId(string code, string uri, string? requestedBy) =>
        code.Length > 0 ? code : $"{uri}|{requestedBy}";

    /// <summary>The same song, asked for by nobody.</summary>
    public PlaybackItem WithoutRequester() =>
        this with
        {
            Id = (Id == RowId("", Uri, RequestedBy)) switch
            {
                true => RowId("", Uri, null),
                false => Id,
            },
            OwnerKey = "",
            RequestedBy = null,
            RequesterUserId = null,
            RequesterPlatform = null,
        };

    /// <summary>
    /// Whether a track an engine names is this item under another id. Spotify can play a request as another
    /// copy of the same song (another release with its own id): the same length to the millisecond, and the
    /// same title apart from brackets and punctuation (live 2026-12-04, the queue waited for it forever).
    /// </summary>
    public bool IsOtherCopy(string uri, string? title, int durationMs) =>
        !string.Equals(uri, Uri, StringComparison.OrdinalIgnoreCase)
        && DurationMs > 0
        && durationMs == DurationMs
        && title is not null
        && TitleKey(title) == TitleKey(Title);

    private static string TitleKey(string title) =>
        string.Concat(title.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
