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

using NomNomzBot.Domain.Music.ValueObjects;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>The erasure of a person: the song keeps playing, but nothing here names them any more.</summary>
public sealed partial class PlaybackDirector
{
    private void ForgetRequester(Guid personId)
    {
        if (Nameless(State.Item, personId) is { } playing)
            State = State with { Item = playing };
        if (Nameless(_youTubeEnding, personId) is { } ending)
            _youTubeEnding = ending;
        _history.ForgetRequester(personId);
        _queue.ForgetRequester(personId);
    }

    /// <summary>The item without its requester; null when it is not a song of this person.</summary>
    private PlaybackItem? Nameless(PlaybackItem? item, Guid personId)
    {
        if (item is null || item.RequesterUserId != personId)
            return null;

        PlaybackItem nameless = item.WithoutRequester();
        // The id of a song without a code holds the name, so the line-up must follow the new id.
        if (_queuedAhead.Remove(item.Id))
            _queuedAhead.Add(nameless.Id);
        if (_linedUpId == item.Id)
            _linedUpId = nameless.Id;

        return nameless;
    }
}
