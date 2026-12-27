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

import type { FakeReply } from '../fakeApi';
import { get, one } from './shape';

// The volumes of the sample channel, with the server's own defaults and limits beside them.
const mix = {
  masterVolume: 80,
  effectiveMasterVolume: 80,
  isMuted: false,
  ttsVolume: 70,
  musicDuckPercent: 40,
  defaultMasterVolume: 100,
  defaultTtsVolume: 100,
  defaultMusicDuckPercent: 100,
  minVolume: 0,
  maxVolume: 100,
  ttsPlaybackVolume: 0.56,
} as const;

export const overlayAudioReplies: FakeReply[] = [
  get('/api/v1/audio-mix', one(mix)),
  get('/api/v1/overlay-theme-color', one({ color: '#FF4F8B' })),
];
