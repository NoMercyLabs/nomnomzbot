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

import { sampleChannel } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { channelPath, get, minutesAgo, one } from './shape';

const secondsPerMinute = 60;

export const streamTitle = 'Cozy build night: a chat bot, one feature at a time';

export const streamGame = 'Software and Game Development';

// What Twitch holds for the channel right now: the title, the category and the tags the page edits.
const stream = {
  title: streamTitle,
  gameName: streamGame,
  tags: ['English', 'Coding', 'Cozy', 'ChatBot'],
  isLive: true,
  viewerCount: sampleChannel.viewers,
  startedAt: minutesAgo(sampleChannel.uptimeMinutes),
  language: 'en',
  lastStreamedAt: minutesAgo(sampleChannel.uptimeMinutes),
  contentLabels: [],
  isBrandedContent: false,
};

// Twitch counts the ad times in seconds since 1970.
function adSchedule() {
  const now = Math.floor(Date.now() / 1000);

  return {
    snoozeCount: 2,
    snoozeRefreshAt: now + 40 * secondsPerMinute,
    nextAdAt: now + 17 * secondsPerMinute,
    duration: 90,
    lastAdAt: now - 43 * secondsPerMinute,
    prerollFreeTime: 0,
  } as const satisfies object;
}

export const streamInfoReplies: FakeReply[] = [
  get(`${channelPath}/stream`, one(stream)),
  get(`${channelPath}/moderation/shield`, one({ enabled: false })),
  get(`${channelPath}/live-ops/ads/schedule`, () =>
    one(adSchedule())),
];
