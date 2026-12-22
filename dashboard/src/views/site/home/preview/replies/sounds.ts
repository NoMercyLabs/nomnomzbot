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
import { get, list, minutesAgo } from './shape';

type Clip = {
  name: string;
  displayName: string;
  durationMs: number;
  defaultVolume: number;
  cooldownSeconds: number;
  minPermissionLevel: string;
  triggerWord: string | null;
  isEnabled: boolean;
};

const clips = [
  {
    name: 'airhorn',
    displayName: 'Airhorn',
    durationMs: 2400,
    defaultVolume: 70,
    cooldownSeconds: 30,
    minPermissionLevel: 'Subscriber',
    triggerWord: 'airhorn',
    isEnabled: true,
  },
  {
    name: 'level-up',
    displayName: 'Level up',
    durationMs: 1800,
    defaultVolume: 60,
    cooldownSeconds: 10,
    minPermissionLevel: 'Everyone',
    triggerWord: 'levelup',
    isEnabled: true,
  },
  {
    name: 'applause',
    displayName: 'Applause',
    durationMs: 5200,
    defaultVolume: 55,
    cooldownSeconds: 60,
    minPermissionLevel: 'Everyone',
    triggerWord: null,
    isEnabled: true,
  },
  {
    name: 'sad-trombone',
    displayName: 'Sad trombone',
    durationMs: 3100,
    defaultVolume: 65,
    cooldownSeconds: 45,
    minPermissionLevel: 'Vip',
    triggerWord: 'oops',
    isEnabled: true,
  },
  {
    name: 'rimshot',
    displayName: 'Rimshot',
    durationMs: 1500,
    defaultVolume: 75,
    cooldownSeconds: 20,
    minPermissionLevel: 'Moderator',
    triggerWord: 'badum',
    isEnabled: false,
  },
] as const satisfies readonly Clip[];

function soundClip(clip: Clip, index: number) {
  return {
    id: `sample-sound-${index}`,
    name: clip.name,
    displayName: clip.displayName,
    mimeType: 'audio/mpeg',
    durationMs: clip.durationMs,
    sizeBytes: clip.durationMs * 16,
    defaultVolume: clip.defaultVolume,
    isEnabled: clip.isEnabled,
    cooldownSeconds: clip.cooldownSeconds,
    minPermissionLevel: clip.minPermissionLevel,
    triggerWord: clip.triggerWord,
    createdAt: minutesAgo(60 * 24 * (20 - index)),
    previewUrl: `/sample/sounds/${clip.name}.mp3`,
  } as const satisfies object;
}

const soundClips = clips.map(soundClip);

export const soundReplies: FakeReply[] = [
  get('/api/v1/sound-clips', list(soundClips)),
];
