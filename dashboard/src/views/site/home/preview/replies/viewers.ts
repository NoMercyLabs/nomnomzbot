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

import type { CommunityRow } from '@/api/community';

import { avatarOf } from '../sampleViewers';
import { sampleColor } from '../sampleChannel';
import { minutesAgo } from './shape';

const day = 60 * 24;

// The made-up people of the sample channel the People page, the chat console and the moderation lists show.
// Every viewer has a Twitch id and an internal id; none belongs to a real account.
export const sampleViewerTable = [
  {
    login: 'daisy_plays',
    roles: ['subscriber', 'regular'],
    messages: 1240,
    watchHours: 86.5,
    commands: 64,
    trust: 'Regular',
    firstSeenDays: 160,
    lastSeenMinutes: 4,
  },
  {
    login: 'toast_goblin',
    roles: ['subscriber', 'regular'],
    messages: 980,
    watchHours: 71.25,
    commands: 41,
    trust: 'Regular',
    firstSeenDays: 140,
    lastSeenMinutes: 9,
  },
  {
    login: 'mod_kris',
    roles: ['moderator', 'regular'],
    messages: 2310,
    watchHours: 120,
    commands: 152,
    trust: 'Trusted',
    firstSeenDays: 300,
    lastSeenMinutes: 2,
  },
  {
    login: 'nite_owl22',
    roles: ['vip', 'regular'],
    messages: 870,
    watchHours: 64.75,
    commands: 33,
    trust: 'Regular',
    firstSeenDays: 210,
    lastSeenMinutes: 15,
  },
  {
    login: 'pixel_moth',
    roles: ['regular'],
    messages: 410,
    watchHours: 31,
    commands: 12,
    trust: 'Known',
    firstSeenDays: 75,
    lastSeenMinutes: 22,
  },
  {
    login: 'late_lurker',
    roles: [],
    messages: 18,
    watchHours: 40.5,
    commands: 2,
    trust: 'Known',
    firstSeenDays: 50,
    lastSeenMinutes: 61,
  },
  {
    login: 'moss_wizard',
    roles: ['subscriber'],
    messages: 133,
    watchHours: 12.5,
    commands: 9,
    trust: 'Known',
    firstSeenDays: 30,
    lastSeenMinutes: 95,
  },
  {
    login: 'tiny_comet',
    roles: [],
    messages: 6,
    watchHours: 1.5,
    commands: 0,
    trust: 'Newcomer',
    firstSeenDays: 2,
    lastSeenMinutes: 134,
  },
] as const;

export type SampleViewer = (typeof sampleViewerTable)[number];

export const twitchIdOf = (login: string): string => `sample-twitch-${login}`;

export const internalIdOf = (login: string): string => `sample-user-${login}`;

export const memberRole = (viewer: SampleViewer, role: string): boolean =>
  viewer.roles.some((own) => own === role);

// A person as a row of the People list.
export function communityRow(viewer: SampleViewer) {
  return {
    platform: 'twitch',
    id: twitchIdOf(viewer.login),
    internalUserId: internalIdOf(viewer.login),
    username: viewer.login,
    displayName: viewer.login,
    profileImageUrl: avatarOf(viewer.login),
    messageCount: viewer.messages,
    watchHours: viewer.watchHours,
    commandsUsed: viewer.commands,
    trustLevel: memberRole(viewer, 'moderator')
      ? 'moderator'
      : viewer.trust.toLowerCase(),
    isBanned: false,
    firstSeen: minutesAgo(viewer.firstSeenDays * day),
    lastSeen: minutesAgo(viewer.lastSeenMinutes),
    color: sampleColor(viewer.login),
    gifted: false,
  } as const satisfies CommunityRow;
}
