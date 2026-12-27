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

import { merge } from '@/lib/array';

import type { FakeReply } from '../fakeApi';
import musicConfig from '../fixtures/music-config.json';
import { sampleColor } from '../sampleChannel';
import { channelPath, fixture, get, one, minutesAgo } from './shape';

const music = `${channelPath}/music`;
const minute = 60_000;

// A drawn record cover: a low sun over the sea, in the colors of the song.
function cover(sky: string, sun: string, sea: string): string {
  const drawing = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 60 60">
    <path fill="${sky}" d="M0 0h60v60H0z"/>
    <circle cx="30" cy="34" r="15" fill="${sun}"/>
    <path fill="${sea}" d="M0 38q15-6 30 0t30 0v22H0z"/>
  </svg>`;

  return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
}

// Invented tracks and artists; no real recording is named. The homepage's live music widgets play these too
// (src/widget-demo/scenes.ts), so a widget shows the songs of the page it floats on.
export const tracks = [
  {
    name: 'Paper Lanterns',
    artist: 'The Marlow Hours',
    cover: cover('#7c2d12', '#fdba74', '#431407'),
    minutes: 3.4,
    by: 'daisy_plays',
  },
  {
    name: 'Low Tide Radio',
    artist: 'Velvet Static',
    cover: cover('#0e7490', '#a5f3fc', '#083344'),
    minutes: 4.1,
    by: 'nite_owl22',
  },
  {
    name: 'Neon Orchard',
    artist: 'Kora Vale',
    cover: cover('#86198f', '#bef264', '#3b0764'),
    minutes: 2.9,
    by: 'pixel_moth',
  },
  {
    name: 'Slow Orbit',
    artist: 'North of Eleven',
    cover: cover('#1e1b4b', '#e0e7ff', '#312e81'),
    minutes: 3.7,
    by: 'late_lurker',
  },
] as const;

const queue = tracks.map((track, index) => ({
  position: index + 1,
  number: index + 1,
  trackName: track.name,
  artist: track.artist,
  imageUrl: track.cover,
  durationMs: Math.round(track.minutes * minute),
  requestedBy: track.by,
  cost: 400,
  requesterId: `sample-viewer-${index}`,
  requesterColor: sampleColor(track.by),
  waitsForMusicPlayer: false,
  code: `S${index + 1}`,
}));

export const nowPlaying = {
  trackName: 'Glass Harbor',
  artist: 'Juniper Lane',
  album: 'Small Hours',
  imageUrl: cover('#be123c', '#fde68a', '#4c0519'),
  durationMs: Math.round(3.6 * minute),
  progressMs: Math.round(1.2 * minute),
  isPlaying: true,
  volume: 65,
  requestedBy: 'mod_kris',
  provider: 'spotify',
  shuffleState: false,
  repeatState: 'off',
  canSetShuffle: true,
  canSetRepeat: true,
  canSkipNext: true,
  canSkipPrevious: true,
  canSeek: true,
  canPause: true,
  canResume: true,
  requesterId: 'sample-viewer-9',
  requesterColor: sampleColor('mod_kris'),
  trackUri: null,
  engine: null,
  itemId: null,
  title: null,
  artists: null,
  albumArtUrl: null,
  muted: false,
  state: 'playing',
};

// The request settings of a fresh install, as the server sends them: its own defaults.
const config = fixture(musicConfig);

const buttons = [
  {
    id: 'sample-button-skip',
    label: 'Skip',
    icon: 'next',
    actionType: 'skipSong',
  },
  {
    id: 'sample-button-pause',
    label: 'Pause',
    icon: 'pause',
    actionType: 'pauseSong',
  },
  {
    id: 'sample-button-like',
    label: 'Save song',
    icon: 'heart',
    actionType: 'saveSong',
  },
].map((button) => ({ ...button, parameters: {} }));

const history = merge(tracks, tracks).map((track, index) => ({
  trackName: track.name,
  artist: track.artist,
  imageUrl: track.cover,
  provider: index % 3 === 0
    ? 'youtube'
    : 'spotify',
  requesterId: `sample-viewer-${index % 4}`,
  requesterName: track.by,
  requestedAt: minutesAgo(8 + index * 14),
  requesterColor: sampleColor(track.by),
}));

const requesters = tracks.map((track, index) => ({
  userId: `sample-viewer-${index}`,
  displayName: track.by,
  count: 48 - index * 11,
  color: sampleColor(track.by),
}));

export const musicReplies: FakeReply[] = [
  get(`${music}/queue`, one({
    nowPlaying,
    queue,
    requestsOpen: true,
    blockedReason: null,
  })),
  get(`${music}/config`, config),
  get(`${music}/config/defaults`, config),
  get(`${music}/blocked-tracks`, one([])),
  get(`${music}/devices`, one([
    {
      id: 'sample-device',
      name: 'Streaming PC',
      type: 'Computer',
      isActive: true,
      volumePercent: 60,
    },
  ])),
  get(`${music}/player-buttons`, one(buttons)),
  get(`${music}/history`, one(history)),
  get(`${music}/top-requesters`, one(requesters)),
];
