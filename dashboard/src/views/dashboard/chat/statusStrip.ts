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

// The status strip above the chat feed: what the streamer must know right now. Each kind is one entry in
// `statusSources`; a new kind is one more entry, its texts under dashboard.chat.strip and nothing else.
import type { Poll, Prediction } from '@/api/liveOps';
import type { OutgoingRaid } from '@/api/raids';
import type { AdSchedule } from '@/api/stream';
import { numberOrNull } from '@/lib/number';
import type { AdBreak } from '@/realtime/adBreak';

export type StatusKind =
  | 'connectionLost' |
  'raidOut' |
  'adRunning' |
  'adComing' |
  'pollEnding' |
  'predictionLocking';

// calm: a dot in the state color only. strong: the strip takes a light tint of it too.
export type StatusTone = 'calm' | 'strong';
export type StatusColor = 'warning' | 'destructive';
export type StatusAction = 'snooze' | 'cancelRaid';

// The moments of one raid, each with its own words under dashboard.chat.strip.kind.
type RaidPhrase = 'raidLeaving' | 'raidLeavingWith' | 'raidDue' | 'raidGone' | 'raidCanceled';

// What the page knows now; every source reads only this.
export type StatusFacts = {
  now: number;
  outgoingRaid: OutgoingRaid | null;
  adSchedule: AdSchedule | null;
  adBreak: AdBreak | null;
  polls: readonly Poll[];
  predictions: readonly Prediction[];
  hubDown: boolean;
};

// One occurrence of a kind. The id names this event, so a closed one comes back for the next event.
type Occurrence = {
  id: string;
  endsAt: number | null;
  title?: string;
  action?: StatusAction;
  // Words that replace those of the kind.
  phrase?: RaidPhrase;
  tone?: StatusTone;
  viewers?: number;
  // The channel the line is about; its picture stands before the text.
  channel?: { name: string; avatarUrl: string | null };
};

type StatusSource = {
  kind: StatusKind;
  priority: number;
  tone: StatusTone;
  color: StatusColor;
  // The person may not close it nor switch it off.
  pinned: boolean;
  read: (facts: StatusFacts) => Occurrence | null;
};

export type StatusItem = Omit<StatusSource, 'read'> & Occurrence & { secondsLeft: number | null };

const SECOND_MS = 1000;
// An ad shows from five minutes before it starts; a poll or prediction in its last minute.
const AD_WARNING_MS = 5 * 60 * SECOND_MS;
const LAST_MINUTE_MS = 60 * SECOND_MS;

function adRunningEnd(adBreak: AdBreak): number {
  return adBreak.startedAt + adBreak.durationSeconds * SECOND_MS;
}

function adIsRunning({ adBreak, now }: StatusFacts): boolean {
  return adBreak !== null && adBreak.startedAt <= now && now < adRunningEnd(adBreak);
}

function inLastMinute(endsAt: number, now: number): boolean {
  return endsAt > now && endsAt - now <= LAST_MINUTE_MS;
}

const raidEndings = new Map<string, RaidPhrase>([
  ['gone', 'raidGone'],
  ['cancelled', 'raidCanceled'],
]);

// Once it is due the line leads with that and leaves the count out: on a phone the end of a long line is cut.
function leavingPhrase(due: boolean, viewers: number): RaidPhrase {
  if (due)
    return 'raidDue';

  return viewers > 0
    ? 'raidLeavingWith'
    : 'raidLeaving';
}

function readRaidOut({ outgoingRaid: raid, now }: StatusFacts): Occurrence | null {
  const isShown = raid !== null && now < Date.parse(raid.showUntil);

  if (!isShown)
    return null;

  const id = `raidOut:${raid.startedAt}`;
  const about = {
    title: raid.toDisplayName,
    channel: { name: raid.toDisplayName, avatarUrl: raid.toAvatarUrl ?? null },
  } as const;
  const ending = raidEndings.get(raid.status);

  // Its own id: a person who closed the countdown still sees how the raid ended.
  if (ending !== undefined)
    return {
      ...about,
      id: `${id}:${raid.status}`,
      endsAt: null,
      phrase: ending,
      tone: 'calm',
    };

  const leavesAt = Date.parse(raid.leavesAt);
  const viewers = numberOrNull(raid.viewerCount) ?? 0;
  const due = now >= leavesAt;

  return {
    ...about,
    id,
    endsAt: due
      ? null
      : leavesAt,
    phrase: leavingPhrase(due, viewers),
    viewers,
    action: 'cancelRaid',
  };
}

function readAdRunning(facts: StatusFacts): Occurrence | null {
  if (facts.adBreak === null || !adIsRunning(facts))
    return null;

  return {
    id: `adRunning:${facts.adBreak.startedAt}`,
    endsAt: adRunningEnd(facts.adBreak),
  };
}

function readAdComing(facts: StatusFacts): Occurrence | null {
  const schedule = facts.adSchedule;
  const nextAdAt = Number(schedule?.nextAdAt ?? 0) * SECOND_MS;
  const ahead = nextAdAt - facts.now;

  if (schedule === null || ahead <= 0 || ahead > AD_WARNING_MS || adIsRunning(facts))
    return null;

  return {
    id: `adComing:${nextAdAt}`,
    endsAt: nextAdAt,
    ...(Number(schedule.snoozeCount) > 0 && { action: 'snooze' }),
  };
}

function readPollEnding({ polls, now }: StatusFacts): Occurrence | null {
  const running = polls
    .filter((poll) =>
      poll.status.toUpperCase() === 'ACTIVE')
    .map((poll) => ({
      poll,
      endsAt: Date.parse(poll.startedAt) + Number(poll.duration) * SECOND_MS,
    }))
    .find(({ endsAt }) =>
      inLastMinute(endsAt, now));

  return running
    ? {
        id: `poll:${running.poll.id}`,
        endsAt: running.endsAt,
        title: running.poll.title,
      }
    : null;
}

function readPredictionLocking({ predictions, now }: StatusFacts): Occurrence | null {
  const open = predictions
    .filter((prediction) =>
      prediction.status.toUpperCase() === 'ACTIVE')
    .map((prediction) => ({
      prediction,
      endsAt: Date.parse(prediction.createdAt) + Number(prediction.predictionWindow) * SECOND_MS,
    }))
    .find(({ endsAt }) =>
      inLastMinute(endsAt, now));

  return open
    ? {
        id: `prediction:${open.prediction.id}`,
        endsAt: open.endsAt,
        title: open.prediction.title,
      }
    : null;
}

export const statusSources = [
  {
    kind: 'connectionLost',
    priority: 100,
    tone: 'strong',
    color: 'destructive',
    pinned: true,
    read: ({ hubDown }) =>
      hubDown
        ? { id: 'connectionLost', endsAt: null }
        : null,
  },
  {
    kind: 'raidOut',
    priority: 95,
    tone: 'strong',
    color: 'warning',
    pinned: false,
    read: readRaidOut,
  },
  {
    kind: 'adRunning',
    priority: 90,
    tone: 'strong',
    color: 'warning',
    pinned: false,
    read: readAdRunning,
  },
  {
    kind: 'adComing',
    priority: 80,
    tone: 'calm',
    color: 'warning',
    pinned: false,
    read: readAdComing,
  },
  {
    kind: 'pollEnding',
    priority: 60,
    tone: 'calm',
    color: 'warning',
    pinned: false,
    read: readPollEnding,
  },
  {
    kind: 'predictionLocking',
    priority: 60,
    tone: 'calm',
    color: 'warning',
    pinned: false,
    read: readPredictionLocking,
  },
] as const satisfies readonly StatusSource[];

// The kinds a person can switch off in the Display panel.
export const switchableKinds: readonly StatusKind[] = statusSources
  .filter((source) =>
    !source.pinned)
  .map((source) =>
    source.kind);

// The permission each action's call needs; a person without it does not see the action.
export const statusActionPermissions = {
  snooze: 'live-ops:ads:write',
  cancelRaid: 'live-ops:raids:write',
} as const satisfies Record<StatusAction, string>;

function secondsUntil(endsAt: number | null, now: number): number | null {
  return endsAt === null
    ? null
    : Math.max(0, Math.ceil((endsAt - now) / SECOND_MS));
}

function toItem(source: StatusSource, facts: StatusFacts): StatusItem | null {
  const occurrence = source.read(facts);

  if (occurrence === null)
    return null;

  return {
    kind: source.kind,
    priority: source.priority,
    tone: source.tone,
    color: source.color,
    pinned: source.pinned,
    ...occurrence,
    secondsLeft: secondsUntil(occurrence.endsAt, facts.now),
  };
}

// Every active state the person did not switch off, the most important first.
export function activeStatus(facts: StatusFacts, hidden: readonly StatusKind[]): StatusItem[] {
  return statusSources
    .filter((source) =>
      source.pinned || !hidden.includes(source.kind))
    .map((source) =>
      toItem(source, facts))
    .filter((item): item is StatusItem =>
      item !== null)
    .sort((first, second) =>
      second.priority - first.priority);
}
