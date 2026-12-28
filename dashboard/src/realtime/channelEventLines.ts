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

import type { ChatLine, ChatLineEvent } from '@/api/chat';
import type { JsonValue } from '@/lib/json';
import {
  pickCount,
  pickText,
  tierOf,
  type ActivityData,
} from '@/views/dashboard/home/components/activityData';

import type { ChannelEventPayload } from './payloads';
import { eventBaseLine } from './redemptionLines';

type Facts = Omit<ChatLineEvent['event'], 'type'>;

type Reader = {
  // Where the data names the person when the event's own user is someone else (the gifter, the raider).
  nameKeys: readonly string[];
  facts: (data: ActivityData) => Facts;
  message?: (data: ActivityData) => string | null;
};

const none = {
  amount: null,
  title: null,
  tier: null,
  months: null,
} as const satisfies Facts;

const amountOf = (...keys: string[]) =>
  (data: ActivityData) =>
    ({ ...none, amount: pickCount(data, ...keys) });

const titled = (data: ActivityData) =>
  ({ ...none, title: pickText(data, 'title') });

const noFacts = () =>
  none;

const person = ['displayName', 'userDisplayName'] as const;

// Every channel event the chat draws, and how its data reads. Others (moderation, music, lockdown) stay out.
const readers = {
  follow: { nameKeys: person, facts: noFacts },
  subscription: {
    nameKeys: person,
    facts: (data) =>
      ({ ...none, tier: tierOf(data.tier) }),
  },
  resub: {
    nameKeys: person,
    facts: (data) => ({
      ...none,
      tier: tierOf(data.tier),
      months: pickCount(data, 'months'),
    }),
    message: (data) =>
      pickText(data, 'message'),
  },
  gift: {
    nameKeys: ['gifterDisplayName'],
    facts: (data) => ({
      ...none,
      tier: tierOf(data.tier),
      amount: pickCount(data, 'count'),
    }),
  },
  cheer: {
    nameKeys: person,
    facts: (data) => ({
      ...none,
      amount: pickCount(data, 'bits'),
      amountDisplay: pickText(data, 'amountDisplay'),
      sticker: pickText(data, 'imageUrl') !== null,
    }),
    message: (data) =>
      pickText(data, 'message'),
  },
  raid: { nameKeys: ['fromDisplayName'], facts: amountOf('viewerCount') },
  hype_train_begin: { nameKeys: [], facts: amountOf('level') },
  hype_train_progress: { nameKeys: [], facts: amountOf('level') },
  hype_train_end: { nameKeys: [], facts: amountOf('level') },
  poll_begin: { nameKeys: [], facts: titled },
  poll_end: { nameKeys: [], facts: titled },
  prediction_begin: { nameKeys: [], facts: titled },
  prediction_lock: { nameKeys: [], facts: titled },
  prediction_end: { nameKeys: [], facts: titled },
  ad_break_begin: { nameKeys: [], facts: amountOf('durationSeconds') },
  shoutout_sent: { nameKeys: ['toDisplayName'], facts: noFacts },
  shoutout_received: {
    nameKeys: ['fromBroadcasterDisplayName'],
    facts: amountOf('viewerCount'),
  },
  moderator_added: { nameKeys: ['userDisplayName'], facts: noFacts },
  moderator_removed: { nameKeys: ['userDisplayName'], facts: noFacts },
  vip_added: { nameKeys: ['userDisplayName'], facts: noFacts },
  vip_removed: { nameKeys: ['userDisplayName'], facts: noFacts },
  stream_online: { nameKeys: [], facts: titled },
  stream_offline: { nameKeys: [], facts: noFacts },
  goal_begin: {
    nameKeys: [],
    facts: (data) =>
      ({ ...titled(data), amount: pickCount(data, 'targetAmount') }),
  },
  goal_end: {
    nameKeys: [],
    facts: (data) =>
      ({ ...titled(data), amount: pickCount(data, 'currentAmount') }),
  },
  charity_start: { nameKeys: [], facts: titled },
  charity_stop: { nameKeys: [], facts: titled },
} as const satisfies Record<string, Reader>;

type DrawnType = keyof typeof readers;

function isDrawn(type: string): type is DrawnType {
  return Object.hasOwn(readers, type);
}

function objectOf(data: JsonValue): ActivityData {
  return typeof data === 'object' && data !== null && !Array.isArray(data)
    ? data
    : {};
}

// A channel event as a chat line, or null for an event the chat does not draw.
export function channelEventLine(payload: ChannelEventPayload): ChatLine | null {
  if (!isDrawn(payload.type))
    return null;

  const reader: Reader = readers[payload.type];
  const data = objectOf(payload.data);
  const name = pickText(data, ...reader.nameKeys) ?? payload.userDisplayName ?? '';
  const who = {
    userId: payload.userId ?? '',
    displayName: name,
    username: name,
    channelId: payload.broadcasterId,
    timestamp: payload.timestamp,
    message: reader.message?.(data) ?? '',
    color: null,
  };
  // The stored event has the same id, so a reload never shows it twice. An older server names no event.
  const eventId = payload.eventId ??
    `${payload.type}:${payload.timestamp}:${payload.userId ?? ''}`;

  return {
    ...eventBaseLine(`event:${eventId}`, who),
    provider: payload.provider ?? 'twitch',
    kind: 'event',
    event: { type: payload.type, ...reader.facts(data) },
  };
}

function isHypeTrain(line: ChatLine): boolean {
  return line.event?.type.startsWith('hype_train_') ?? false;
}

// A hype train reports every contribution; the chat shows only a new level.
export function isRepeatStep(feed: readonly ChatLine[], line: ChatLine): boolean {
  if (line.event?.type !== 'hype_train_progress')
    return false;

  const lastTrain = feed.filter(isHypeTrain).at(-1);

  return (lastTrain?.event?.amount ?? 0) >= (line.event.amount ?? 0);
}
