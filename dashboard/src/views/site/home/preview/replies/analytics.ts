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
import { channelPath, get, list, minutesAgo, one } from './shape';

const dayMinutes = 60 * 24;
const history = 365;

// A calendar day `back` days before today, as YYYY-MM-DD.
function dayOf(back: number): string {
  return minutesAgo(back * dayMinutes).slice(0, 10);
}

// A steady wave with a weekend lift, so the chart reads as a real month and needs no random numbers.
function wave(back: number, base: number, swing: number): number {
  const weekend = back % 7 < 2
    ? 1.25
    : 1;

  return Math.round((base + swing * Math.sin(back / 2.3)) * weekend);
}

function dailyRow(back: number) {
  const streamed = back % 7 !== 3;

  return {
    activityDate: dayOf(back),
    uniqueChatters: streamed
      ? wave(back, 46, 11)
      : 0,
    totalMessages: streamed
      ? wave(back, 1240, 320)
      : 0,
    totalWatchSeconds: streamed
      ? wave(back, 410_000, 80_000)
      : 0,
    newFollowers: streamed
      ? wave(back, 6, 3)
      : 1,
    newSubscribers: streamed
      ? wave(back, 3, 2)
      : 0,
    bitsCheered: streamed
      ? wave(back, 340, 160)
      : 0,
    commandsRun: streamed
      ? wave(back, 170, 45)
      : 0,
    redemptionsCount: streamed
      ? wave(back, 38, 12)
      : 0,
    songRequests: streamed
      ? wave(back, 24, 9)
      : 0,
    currencyEarnedTotal: streamed
      ? wave(back, 41_000, 9000)
      : 0,
    currencySpentTotal: streamed
      ? wave(back, 22_000, 6000)
      : 0,
    gamesPlayed: streamed
      ? 2
      : 0,
    peakViewers: streamed
      ? wave(back, 52, 14)
      : null,
  };
}

const days = Array.from({ length: history }, (_, back) =>
  dailyRow(back)).reverse();

const streamNames = [
  ['Building a new overlay with chat', 'Software and Game Development'],
  ['The feather gets a hat', 'Software and Game Development'],
  ['Bug hunt, chat picks the bug', 'Software and Game Development'],
  ['Cozy farming night', 'Stardew Valley'],
  ['Drop game tournament', 'Just Chatting'],
] as const;

const streams = days
  .filter((day) => Number(day.totalMessages) > 0)
  .reverse()
  .map((day, index) => {
    const [title, game] = streamNames[index % streamNames.length] ?? streamNames[0];
    const seconds = 3 * 3600 + (index % 4) * 1800;
    const started = `${day.activityDate}T18:00:00.000Z`;

    return {
      streamId: `sample-stream-${index}`,
      title,
      gameName: game,
      startedAt: started,
      endedAt: new Date(Date.parse(started) + seconds * 1000).toISOString(),
      durationSeconds: seconds,
      peakViewers: day.peakViewers,
      totalMessages: day.totalMessages,
      uniqueChatters: day.uniqueChatters,
      newFollowers: day.newFollowers,
    };
  });

function inRange(url: URL): typeof days {
  const from = url.searchParams.get('from') ?? '';

  return days.filter((day) => day.activityDate >= from);
}

function sum(rows: typeof days, key: 'totalMessages' | 'newFollowers' | 'newSubscribers' | 'bitsCheered' | 'commandsRun' | 'redemptionsCount' | 'songRequests' | 'currencyEarnedTotal' | 'currencySpentTotal'): number {
  return rows.reduce((total, row) => total + Number(row[key]), 0);
}

function summary(url: URL) {
  const rows = inRange(url);
  const peaks = rows.map((row) => Number(row.peakViewers ?? 0));

  return {
    from: url.searchParams.get('from') ?? dayOf(29),
    to: url.searchParams.get('to') ?? dayOf(0),
    totalMessages: sum(rows, 'totalMessages'),
    newFollowers: sum(rows, 'newFollowers'),
    newSubscribers: sum(rows, 'newSubscribers'),
    bitsCheered: sum(rows, 'bitsCheered'),
    commandsRun: sum(rows, 'commandsRun'),
    redemptionsCount: sum(rows, 'redemptionsCount'),
    songRequests: sum(rows, 'songRequests'),
    currencyEarnedTotal: sum(rows, 'currencyEarnedTotal'),
    currencySpentTotal: sum(rows, 'currencySpentTotal'),
    peakViewers: Math.max(...peaks),
    deltas: {
      messagesPct: 12.4,
      followersPct: 8.1,
      subscribersPct: 21.5,
      bitsPct: -4.2,
      commandsPct: 6.7,
      redemptionsPct: 15.3,
    },
  };
}

// Different people per month: more than the busiest day, far less than the days added up.
function monthlyChatters(url: URL) {
  const busiest = new Map<string, number>();

  for (const day of inRange(url)) {
    const month = `${day.activityDate.slice(0, 7)}-01`;
    const most = busiest.get(month) ?? 0;

    busiest.set(month, Math.max(most, day.uniqueChatters));
  }

  return [...busiest].map(([month, most]) => ({ month, uniqueChatters: most * 3 }));
}

// Every weekday and hour gets a count, heaviest in the evening, so the heat grid has a clear shape.
const chatHours = {
  timeZone: 'UTC',
  cells: Array.from({ length: 7 * 24 }, (_, index) => {
    const hour = index % 24;
    const dayOfWeek = Math.floor(index / 24);
    const evening = Math.max(0, 1 - Math.abs(hour - 20) / 6);
    // Each weekday has its own pull, and the weekend is the heaviest.
    const pull = [0.8, 0.95, 0.7, 1.1, 1.3, 1.6, 1.4][dayOfWeek] ?? 1;

    return {
      dayOfWeek,
      hour,
      messages: Math.round(evening * 240 * pull),
      chatters: Math.round(evening * 22 * pull),
    };
  }),
};

// The same sample numbers, for the home page's own analytics screen.
export { chatHours as sampleChatHours, days as sampleDays };

export const analyticsReplies: FakeReply[] = [
  get(`${channelPath}/analytics/channel/summary`, (url) =>
    one(summary(url))),
  get(`${channelPath}/analytics/channel/daily`, (url) =>
    one(inRange(url))),
  get(`${channelPath}/analytics/channel/chat-hours`, one(chatHours)),
  get(`${channelPath}/analytics/channel/monthly-chatters`, (url) =>
    one(monthlyChatters(url))),
  get(`${channelPath}/analytics/streams`, list(streams)),
];
