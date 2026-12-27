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

import {
  musicHistoryKey,
  musicQueueKey,
  musicTopRequestersKey,
  type MusicQueue,
  type NowPlaying,
} from '@/api/music';

import type { HubEventHandler } from './hubEvent';
import type { MusicStatePayload, MusicTrackPayload } from './payloads';

const musicKeys = [musicQueueKey, musicHistoryKey, musicTopRequestersKey] as const;

// The forecast song as the panel's now-playing card: playing from 0 ms, with nobody's request on it yet.
function forecastCard(current: NowPlaying, track: MusicTrackPayload): NowPlaying {
  return {
    ...current,
    trackName: track.trackName,
    title: track.trackName,
    artist: track.artist,
    artists: [track.artist],
    album: track.album,
    imageUrl: track.albumArtUrl,
    albumArtUrl: track.albumArtUrl,
    durationMs: track.durationMs,
    progressMs: track.progressMs,
    isPlaying: true,
    provider: track.provider,
    trackUri: track.trackUri ?? null,
    requestedBy: null,
    requesterId: null,
    requesterColor: null,
    requesterPlatform: null,
    itemId: null,
    isSaved: null,
  };
}

// A confirmed change marks the music pages stale. A forecast (the predicted next song, sent when the playing
// song should end) is written into the cached panel at once: a refetch at that moment still returns the old
// song. The confirmed change follows within about a second and refetches the real state.
export const musicStateChanged = {
  event: 'MusicStateChanged',
  handle: ({ queries, channelId }, payload) => {
    const track = payload.currentTrack;

    if (payload.isForecast !== true || !track) {
      for (const key of musicKeys) {
        void queries.invalidateQueries({ queryKey: key(channelId) });
      }

      return;
    }

    queries.setQueryData<MusicQueue>(musicQueueKey(channelId), (queue) => {
      if (!queue?.nowPlaying)
        return queue;

      return { ...queue, nowPlaying: forecastCard(queue.nowPlaying, track) };
    });
  },
} as const satisfies HubEventHandler<MusicStatePayload>;
