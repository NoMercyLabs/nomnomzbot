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

import { describe, expect, it } from 'vitest';
import type { MusicQueue } from '@/api/music';
import type { JsonObject } from '@/lib/json';
import { liveMusicOf, withLiveSamples } from '../preview/live-music';
import { logText } from '../preview/preview-log';
import { loadPreviewSdk } from '../preview/preview-sdk';

const PLAYING: MusicQueue = {
  nowPlaying: {
    trackName: 'Real Song',
    title: 'Real Song',
    artist: 'Real Artist',
    artists: ['Real Artist', 'Guest'],
    imageUrl: 'https://img.example/real.jpg',
    albumArtUrl: 'https://img.example/real.jpg',
    durationMs: 180000,
    progressMs: 30000,
    isPlaying: true,
    volume: 55,
    muted: false,
    requestedBy: 'viewer1',
    requesterColor: '#112233',
    provider: 'spotify',
    engine: 'spotify',
    itemId: 'item-1',
    trackUri: 'spotify:track:real',
    isSaved: true,
    shuffleState: false,
    repeatState: 'off',
    canSetShuffle: true,
    canSetRepeat: true,
    canSkipNext: true,
    canSkipPrevious: true,
    canSeek: true,
    canPause: true,
    canResume: true,
    state: 'playing',
  },
  queue: [
    {
      position: 1,
      number: 1,
      trackName: 'Next Song',
      artist: 'Next Artist',
      imageUrl: null,
      durationMs: 215000,
      requestedBy: 'viewer2',
      cost: 0,
      waitsForMusicPlayer: false,
      code: 'S1',
    },
  ],
  requestsOpen: true,
};

const IDLE: MusicQueue = {
  nowPlaying: null,
  queue: [],
  requestsOpen: true,
};

type Told = {
  kind: string;
  what?: string;
  live?: boolean;
};
type PreviewWindow = Window & {
  eval: (code: string) => void;
  NomNomz: { data: { nowPlaying: () => Promise<JsonObject>; queue: () => Promise<JsonObject[]> } };
  WIDGET_PREVIEW_NOW_PLAYING?: JsonObject | null;
  WIDGET_PREVIEW_QUEUE?: JsonObject[] | null;
  WIDGET_SETTINGS?: JsonObject;
};

let told: Told[] = [];

type Injected = { nowPlaying?: JsonObject | null; queue?: JsonObject[] | null };

async function runSdk(inject: Injected): Promise<PreviewWindow> {
  const frame = document.createElement('iframe');

  document.body.append(frame);
  const view = frame.contentWindow as PreviewWindow;

  told = [];

  Object.assign(view, {
    WIDGET_SETTINGS: {},
    WIDGET_PREVIEW_NOW_PLAYING: inject.nowPlaying ?? null,
    WIDGET_PREVIEW_QUEUE: inject.queue ?? null,
  });

  Object.defineProperty(view, 'parent', {
    value: {
      postMessage: (message: { __nnzPreview: Told }) => told.push(message.__nnzPreview),
    },
  });

  view.eval(await loadPreviewSdk());

  return view;
}

describe('the preview SDK data reads', () => {
  it('answers the injected now-playing track and queue, and tells the log they are live', async () => {
    const music = liveMusicOf(PLAYING);
    const view = await runSdk(music);

    const track = await view.NomNomz.data.nowPlaying();
    const queue = await view.NomNomz.data.queue();

    expect(track).toMatchObject({
      title: 'Real Song',
      artists: ['Real Artist', 'Guest'],
      state: 'playing',
    });

    expect(queue).toEqual([expect.objectContaining({ trackName: 'Next Song', durationMs: 215000 })]);

    expect(told.filter((entry) => entry.kind === 'data').map((entry) => [entry.what, entry.live])).toEqual([
      ['nowPlaying', true],
      ['queue', true],
    ]);
  });

  it('answers the fixture, marked as a sample, when nothing plays', async () => {
    const view = await runSdk(liveMusicOf(IDLE));

    const track = await view.NomNomz.data.nowPlaying();

    expect(track).toMatchObject({ track: 'Preview Track' });
    expect(told.find((entry) => entry.what === 'nowPlaying')?.live).toBe(false);
  });

  it('answers the next read with the new song after a live update, without a restart', async () => {
    const view = await runSdk(liveMusicOf(PLAYING));
    const changed = liveMusicOf({
      ...PLAYING,
      nowPlaying: {
        ...PLAYING.nowPlaying!,
        title: 'Second Song',
        trackName: 'Second Song',
      },
    });

    view.dispatchEvent(new MessageEvent('message', { data: { __nnzLive: changed } }));

    expect(await view.NomNomz.data.nowPlaying()).toMatchObject({ title: 'Second Song' });
  });
});

describe('the fire samples of the music events', () => {
  const stock: JsonObject = {
    'music.nowPlaying': { title: 'Test Track' },
    now_playing: { track: 'Test Track' },
    sr_queue: { items: [] },
    track_saved_changed: { track: 'Test Track', isSaved: true },
    other: { keep: 1 },
  };
  const NOW = '2026-12-12T20:00:00.000Z';

  it('builds every music sample from the real track and queue', () => {
    const samples = withLiveSamples(stock, PLAYING, NOW);

    expect(samples['music.nowPlaying']).toMatchObject({
      engine: 'spotify',
      title: 'Real Song',
      durationMs: 180000,
      progressMs: 30000,
    });

    expect(samples.now_playing).toEqual({
      isPlaying: true,
      track: 'Real Song',
      artist: 'Real Artist, Guest',
      artUrl: 'https://img.example/real.jpg',
      provider: 'spotify',
      trackUri: 'spotify:track:real',
      durationMs: 180000,
      progressMs: 30000,
      observedAt: NOW,
      requestedBy: 'viewer1',
      requestedByColor: '#112233',
    });

    expect(samples.sr_queue).toEqual({
      items: [{
        title: 'Next Song',
        requestedBy: 'viewer2',
        durationSec: 215,
        number: 1,
        code: '',
      }],
    });

    expect(samples.track_saved_changed).toEqual({
      trackUri: 'spotify:track:real',
      track: 'Real Song',
      artist: 'Real Artist, Guest',
      isSaved: true,
    });

    expect(samples.other).toEqual({ keep: 1 });
  });

  it('keeps the stock samples when nothing plays and the queue is empty', () => {
    expect(withLiveSamples(stock, IDLE, NOW)).toEqual(stock);
    expect(withLiveSamples(stock, undefined, NOW)).toEqual(stock);
  });
});

describe('the preview log row of a data read', () => {
  it('names a live read as live and any other read as a preview sample', () => {
    expect(logText({
      kind: 'data',
      what: 'nowPlaying',
      key: null,
      live: true,
    })).toEqual({
      key: 'previewLogDataLive',
      values: { what: 'nowPlaying' },
    });

    expect(logText({
      kind: 'data',
      what: 'nowPlaying',
      key: null,
    })).toEqual({
      key: 'previewLogData',
      values: { what: 'nowPlaying' },
    });
  });
});
