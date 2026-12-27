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

using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.ValueObjects;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>Finds the queued song a step names: by its code, or by the number <c>!queue</c> shows.</summary>
internal static class QueuedSongLookup
{
    /// <summary>What a next step can read about the song that was moved.</summary>
    public static readonly IReadOnlyList<string> OutputVariables =
    [
        "song.name",
        "song.artist",
        "song.code",
    ];

    /// <summary>
    /// The song and its place, or null when nothing in the queue has that code or number. A code wins, so a
    /// code made only of digits still names its own song.
    /// </summary>
    public static (MusicQueueItem Item, QueuedSongRef Ref)? Find(MusicQueue queue, string? text)
    {
        string? code = SongCode.TryParse(text);
        for (int position = 0; code is not null && position < queue.Queue.Count; position++)
        {
            if (string.Equals(queue.Queue[position].Code, code, StringComparison.OrdinalIgnoreCase))
                return At(queue, position);
        }

        if (!int.TryParse(text, out int number))
            return null;

        int? numbered = QueueNumbering.PositionOf(number, queue.Queue.Count);
        return numbered is { } found ? At(queue, found) : null;
    }

    public static void Publish(IDictionary<string, string> variables, MusicQueueItem item)
    {
        variables["song.name"] = item.TrackName;
        variables["song.artist"] = item.Artist;
        variables["song.code"] = item.Code;
    }

    public static string NotFoundMessage(string? text) =>
        string.IsNullOrWhiteSpace(text) switch
        {
            true => "No song was named. Fill in the song code or its number in the queue.",
            false =>
                $"No song in the queue has the code or number \"{text.Trim()}\". Use !queue to see them.",
        };

    private static (MusicQueueItem Item, QueuedSongRef Ref) At(MusicQueue queue, int position)
    {
        MusicQueueItem item = queue.Queue[position];
        return (item, new(position, item.Code));
    }
}
