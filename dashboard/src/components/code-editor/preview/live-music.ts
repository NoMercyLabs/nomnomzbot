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

// The channel's real music state, shaped the way the live overlay delivers it, so the editor preview and the fire bar
// use the song that plays on stream instead of a stock sample.
import { computed, type ComputedRef } from 'vue';
import { useMusicQueue, type MusicQueue, type NowPlaying, type QueueItem } from '@/api/music';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { JsonObject } from '@/lib/json';

/** What data.nowPlaying() and data.queue() answer, and the frame globals that carry it. */
export type LiveMusic = {
  nowPlaying: JsonObject | null;
  queue: JsonObject[] | null;
};

const MS_PER_SECOND = 1000;

function trackNameOf(track: NowPlaying): string {
  return track.title ?? track.trackName ?? '';
}

function artistsOf(track: NowPlaying): string[] {
  if (track.artists && track.artists.length > 0)
    return track.artists;

  return track.artist
    ? [track.artist]
    : [];
}

function stateOf(track: NowPlaying): string {
  if (track.state)
    return track.state;

  return track.isPlaying
    ? 'playing'
    : 'pausedByOwner';
}

/** The music.nowPlaying wire shape (NnzNowPlayingShapeDto) of the track playing now. */
export function nowPlayingShape(track: NowPlaying): JsonObject {
  return {
    engine: track.engine ?? track.provider,
    itemId: track.itemId ?? null,
    title: trackNameOf(track),
    artists: artistsOf(track),
    albumArtUrl: track.albumArtUrl ?? track.imageUrl ?? null,
    durationMs: Number(track.durationMs),
    progressMs: Number(track.progressMs),
    isPlaying: track.isPlaying,
    requestedBy: track.requestedBy ?? null,
    volume: Number(track.volume),
    muted: track.muted,
    state: stateOf(track),
    blockedReason: null,
  };
}

/** The now_playing widget payload (NnzNowPlayingWidgetPayload) of the track playing now. */
function nowPlayingPayload(track: NowPlaying, observedAt: string): JsonObject {
  return {
    isPlaying: track.isPlaying,
    track: trackNameOf(track),
    artist: artistsOf(track).join(', '),
    artUrl: track.albumArtUrl ?? track.imageUrl ?? null,
    provider: track.engine ?? track.provider,
    trackUri: track.trackUri ?? null,
    durationMs: Number(track.durationMs),
    progressMs: Number(track.progressMs),
    observedAt,
    requestedBy: track.requestedBy ?? null,
    requestedByColor: track.requesterColor ?? null,
  };
}

/** One row of data.queue() (NnzMusicQueueItem). */
export function queueRow(item: QueueItem): JsonObject {
  return {
    trackName: item.trackName,
    artist: item.artist,
    imageUrl: item.imageUrl ?? null,
    durationMs: Number(item.durationMs),
    requestedBy: item.requestedBy ?? null,
    cost: Number(item.cost),
    code: '',
    inFlight: false,
  };
}

function srQueueRow(item: QueueItem): JsonObject {
  return {
    title: item.trackName,
    requestedBy: item.requestedBy ?? '',
    durationSec: Math.round(Number(item.durationMs) / MS_PER_SECOND),
    number: Number(item.number),
    code: '',
  };
}

/** The live reads for a queue answer: nothing playing leaves nowPlaying empty, so the fixture answers. */
export function liveMusicOf(state: MusicQueue | undefined) {
  return {
    nowPlaying: state?.nowPlaying
      ? nowPlayingShape(state.nowPlaying)
      : null,
    queue: state
      ? state.queue.map(queueRow)
      : null,
  } as const satisfies LiveMusic;
}

/**
 * The fire bar's stock samples with the music events built from the real track and queue. Nothing playing keeps the
 * server's stock sample; the author's own edited samples are applied after this, so they win.
 */
export function withLiveSamples(
  stock: JsonObject,
  state: MusicQueue | undefined,
  observedAt: string,
): JsonObject {
  const samples: JsonObject = { ...stock };
  const track = state?.nowPlaying;

  if (track) {
    samples['music.nowPlaying'] = nowPlayingShape(track);
    samples.now_playing = nowPlayingPayload(track, observedAt);

    if (track.trackUri && typeof track.isSaved === 'boolean') {
      samples.track_saved_changed = {
        trackUri: track.trackUri,
        track: trackNameOf(track),
        artist: artistsOf(track).join(', '),
        isSaved: track.isSaved,
      };
    }
  }

  if (state && state.queue.length > 0) {
    samples.sr_queue = { items: state.queue.map(srQueueRow) };
  }

  return samples;
}

/** The stock samples as of now, for the fire bar to read each time it needs one. */
export function liveStockSamples(stock: JsonObject, state: MusicQueue | undefined): JsonObject {
  return withLiveSamples(stock, state, new Date().toISOString());
}

/** The current channel's live music, kept fresh by the realtime layer's writes into the queue cache. */
export function useLiveMusic() {
  const { channelId } = useCurrentChannel();
  const query = useMusicQueue(channelId);
  const state = computed<MusicQueue | undefined>(() => query.data.value);
  const music = computed<LiveMusic>(() => liveMusicOf(state.value));

  return { state, music } as const satisfies {
    state: ComputedRef<MusicQueue | undefined>;
    music: ComputedRef<LiveMusic>;
  };
}
