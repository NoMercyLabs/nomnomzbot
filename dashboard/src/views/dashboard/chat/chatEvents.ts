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

// Which chat lines are channel events, how loud each one is, and what it says. Stoney may mute the sound of
// alerts, so the feed is where he still sees that something happened: a bigger event looks bigger.
import type { Component } from 'vue';
import ArrowUp from '~icons/nnz/arrow-up';
import Gem from '~icons/nnz/gem';
import LaurelCrown from '~icons/nnz/laurel-crown';
import RightHandGiveLove from '~icons/nnz/right-hand-give-love';
import Sparkles from '~icons/nnz/sparkles';

import type { ChatLine } from '@/api/chat';
import { lookup, merge } from '@/lib/array';
import { cheerWords, isMoney, type CheerWords } from '@/lib/cheer';
import { tierOf } from '@/views/dashboard/home/components/activityData';
import { activityIcon } from '@/views/dashboard/home/components/activityKinds';

import type { LineTone } from './lineTone';

// quiet: more than a message, never more than it needs. clear: a supporter did something. loud: a crowd or
// big money arrived. A held message that needs an answer still outranks all three.
export type EventLevel = 'quiet' | 'clear' | 'loud';

export const eventGroups = [
  'stream',
  'raids',
  'hypeTrain',
  'subs',
  'cheers',
  'redemptions',
  'follows',
  'shoutouts',
  'polls',
  'goals',
  'roles',
  'adBreaks',
  'milestones',
] as const;

export type EventGroup = typeof eventGroups[number];

type EventKindSpec = {
  group: EventGroup;
  level: EventLevel;
  tone: LineTone;
  icon: Component;
  // The amount from which the kind is loud: a gift bomb of 5 subs, a cheer of 1000 Bits.
  loudFrom?: number;
};

const eventKinds = {
  streamOnline: {
    group: 'stream',
    level: 'clear',
    tone: 'primary',
    icon: activityIcon('stream.online'),
  },
  streamOffline: {
    group: 'stream',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('stream.offline'),
  },
  raid: {
    group: 'raids',
    level: 'loud',
    tone: 'primary',
    icon: activityIcon('channel.raid'),
  },
  unraid: {
    group: 'raids',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.raid'),
  },
  hypeTrainBegin: {
    group: 'hypeTrain',
    level: 'loud',
    tone: 'primary',
    icon: activityIcon('channel.hype_train.begin'),
  },
  hypeTrainLevel: {
    group: 'hypeTrain',
    level: 'loud',
    tone: 'primary',
    icon: activityIcon('channel.hype_train.begin'),
  },
  hypeTrainEnd: {
    group: 'hypeTrain',
    level: 'clear',
    tone: 'primary',
    icon: activityIcon('channel.hype_train.end'),
  },
  giftBomb: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: activityIcon('channel.subscription.gift'),
    loudFrom: 5,
  },
  subGift: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: activityIcon('channel.subscription.gift'),
  },
  sub: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: activityIcon('channel.subscribe'),
  },
  resub: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: activityIcon('channel.subscription.message'),
  },
  upgrade: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: ArrowUp,
  },
  payItForward: {
    group: 'subs',
    level: 'clear',
    tone: 'violet',
    icon: Sparkles,
  },
  cheer: {
    group: 'cheers',
    level: 'clear',
    tone: 'info',
    icon: activityIcon('channel.cheer'),
    loudFrom: 1000,
  },
  bitsBadge: {
    group: 'cheers',
    level: 'clear',
    tone: 'info',
    icon: LaurelCrown,
  },
  charity: {
    group: 'cheers',
    level: 'clear',
    tone: 'success',
    icon: RightHandGiveLove,
  },
  redemption: {
    group: 'redemptions',
    level: 'clear',
    tone: 'info',
    icon: activityIcon('channel.channel_points_custom_reward_redemption.add'),
  },
  follow: {
    group: 'follows',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.follow'),
  },
  shoutoutReceived: {
    group: 'shoutouts',
    level: 'clear',
    tone: 'primary',
    icon: activityIcon('channel.shoutout.receive'),
  },
  shoutoutSent: {
    group: 'shoutouts',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.shoutout.create'),
  },
  pollBegin: {
    group: 'polls',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.poll.begin'),
  },
  pollEnd: {
    group: 'polls',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.poll.end'),
  },
  predictionBegin: {
    group: 'polls',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.prediction.begin'),
  },
  predictionLock: {
    group: 'polls',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.prediction.lock'),
  },
  predictionEnd: {
    group: 'polls',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.prediction.end'),
  },
  goalBegin: {
    group: 'goals',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.goal.begin'),
  },
  goalEnd: {
    group: 'goals',
    level: 'clear',
    tone: 'success',
    icon: activityIcon('channel.goal.end'),
  },
  charityStart: {
    group: 'goals',
    level: 'clear',
    tone: 'success',
    icon: activityIcon('channel.charity_campaign.start'),
  },
  charityStop: {
    group: 'goals',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.charity_campaign.stop'),
  },
  moderatorAdded: {
    group: 'roles',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.moderator.add'),
  },
  moderatorRemoved: {
    group: 'roles',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.moderator.remove'),
  },
  vipAdded: {
    group: 'roles',
    level: 'quiet',
    tone: 'neutral',
    icon: Gem,
  },
  vipRemoved: {
    group: 'roles',
    level: 'quiet',
    tone: 'neutral',
    icon: Gem,
  },
  adBreak: {
    group: 'adBreaks',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.ad_break.begin'),
  },
  watchStreak: {
    group: 'milestones',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('engagement.watch_streak'),
  },
  modiversary: {
    group: 'milestones',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('engagement.modiversary'),
  },
  giftedDrops: {
    group: 'milestones',
    level: 'quiet',
    tone: 'neutral',
    icon: activityIcon('channel.subscription.gift'),
  },
} as const satisfies Record<string, EventKindSpec>;

export type EventKind = keyof typeof eventKinds;

// A Twitch chat notice and the event kind it tells. An announcement is not an event: it keeps its own line.
const noticeKinds = {
  sub: 'sub',
  resub: 'resub',
  sub_gift: 'subGift',
  community_sub_gift: 'giftBomb',
  gift_paid_upgrade: 'upgrade',
  prime_paid_upgrade: 'upgrade',
  pay_it_forward: 'payItForward',
  raid: 'raid',
  unraid: 'unraid',
  bits_badge_tier: 'bitsBadge',
  charity_donation: 'charity',
  watch_streak: 'watchStreak',
  modiversary: 'modiversary',
  gifted_drops_summary: 'giftedDrops',
} as const satisfies Record<string, EventKind>;

// A channel event the hub pushed and the kind it tells.
const channelEventKinds = {
  follow: 'follow',
  subscription: 'sub',
  resub: 'resub',
  gift: 'giftBomb',
  cheer: 'cheer',
  raid: 'raid',
  hype_train_begin: 'hypeTrainBegin',
  hype_train_progress: 'hypeTrainLevel',
  hype_train_end: 'hypeTrainEnd',
  poll_begin: 'pollBegin',
  poll_end: 'pollEnd',
  prediction_begin: 'predictionBegin',
  prediction_lock: 'predictionLock',
  prediction_end: 'predictionEnd',
  ad_break_begin: 'adBreak',
  shoutout_sent: 'shoutoutSent',
  shoutout_received: 'shoutoutReceived',
  moderator_added: 'moderatorAdded',
  moderator_removed: 'moderatorRemoved',
  vip_added: 'vipAdded',
  vip_removed: 'vipRemoved',
  stream_online: 'streamOnline',
  stream_offline: 'streamOffline',
  goal_begin: 'goalBegin',
  goal_end: 'goalEnd',
  charity_start: 'charityStart',
  charity_stop: 'charityStop',
} as const satisfies Record<string, EventKind>;

// An amount set apart on the line, each with its own words: 12 months, 500 Bits, 30 viewers.
export type EventAmountKey =
  | 'viewers' |
  'bits' |
  'kicks' |
  'price' |
  'tier' |
  'months' |
  'gifts' |
  'level' |
  'seconds' |
  'target' |
  'reached';

export type EventAmount = { key: EventAmountKey; value: number | string };

export type ChatEvent = {
  kind: EventKind;
  group: EventGroup;
  level: EventLevel;
  tone: LineTone;
  icon: Component;
  amounts: readonly EventAmount[];
  // A poll's or a prediction's question, a stream's title, the name of a goal or a charity.
  title: string | null;
  // Who got a gifted sub.
  recipient: string | null;
  // The line's name, and the words between the person and the amount.
  labelKey: string;
  verbKey: string;
};

const personlessGroups: ReadonlySet<EventGroup> =
  new Set(['stream', 'hypeTrain', 'polls', 'goals', 'adBreaks']);

// True when a person did it, so the line must name someone.
export function hasPerson(event: ChatEvent): boolean {
  return !personlessGroups.has(event.group);
}

// A cheer a person typed: still a chat message, so the chat draws it as a message line with an event header.
export function isCheerMessage(line: ChatLine): boolean {
  return !line.event && (line.kind ?? 'message') === 'message' && Number(line.bitsAmount) > 0;
}

function kindOf(line: ChatLine): EventKind | null {
  if (line.event)
    return lookup(channelEventKinds, line.event.type) ?? null;

  if (line.redemption)
    return 'redemption';

  if (line.kind === 'notice') {
    const notice = line.noticeType?.replace(/^shared_chat_/, '');

    return lookup(noticeKinds, notice) ?? null;
  }

  if (isCheerMessage(line))
    return 'cheer';

  return null;
}

function amount(key: EventAmountKey, value: number | string | null | undefined): EventAmount[] {
  return value === null || value === undefined || value === ''
    ? []
    : [{ key, value }];
}

// The amounts a line carries, from the hub's event facts or the Twitch notice's fields.
function amountsOf(kind: EventKind, line: ChatLine) {
  const facts = line.event;

  if (kind === 'raid')
    return amount('viewers', facts?.amount ?? line.raidViewerCount);

  if (kind === 'shoutoutReceived')
    return amount('viewers', facts?.amount);

  if (kind === 'hypeTrainBegin' || kind === 'hypeTrainLevel' || kind === 'hypeTrainEnd')
    return amount('level', facts?.amount);

  if (kind === 'adBreak')
    return amount('seconds', facts?.amount);

  if (kind === 'goalBegin')
    return amount('target', facts?.amount);

  if (kind === 'goalEnd')
    return amount('reached', facts?.amount);

  const tier = amount('tier', facts?.tier ?? tierOf(line.subTier ?? undefined));

  if (kind === 'giftBomb')
    return merge(amount('gifts', facts?.amount ?? line.giftCount), tier);

  if (kind === 'sub' || kind === 'subGift')
    return tier;

  if (kind === 'resub')
    return merge(tier, amount('months', facts?.months ?? line.cumulativeMonths));

  return [] as const satisfies readonly EventAmount[];
}

function cheerOf(line: ChatLine): CheerWords {
  return cheerWords({
    platform: line.provider ?? 'twitch',
    count: Number(line.event?.amount ?? line.bitsAmount),
    price: line.event?.amountDisplay ?? null,
    sticker: line.event?.sticker ?? false,
  });
}

// Loud from the kind's own count. Kicks have no such line, and a Super Chat is money: always loud.
function loudness(spec: EventKindSpec, amounts: readonly EventAmount[]): EventLevel {
  const counted = amounts.find((item) =>
    item.key === 'bits' || item.key === 'gifts');
  const loud = spec.loudFrom !== undefined && Number(counted?.value ?? 0) >= spec.loudFrom;

  return loud
    ? 'loud'
    : spec.level;
}

// The event a chat line tells, or null for a normal message, an announcement or a moderation line.
export function chatEventOf(line: ChatLine): ChatEvent | null {
  const kind = kindOf(line);

  if (kind === null)
    return null;

  const spec: EventKindSpec = eventKinds[kind];
  const cheer = kind === 'cheer'
    ? cheerOf(line)
    : null;
  const amounts = cheer
    ? amount(cheer.amount?.key ?? 'bits', cheer.amount?.value)
    : amountsOf(kind, line);

  return {
    kind,
    group: spec.group,
    level: cheer && isMoney(cheer.kind)
      ? 'loud'
      : loudness(spec, amounts),
    tone: spec.tone,
    icon: spec.icon,
    amounts,
    title: line.event?.title ?? null,
    recipient: line.recipientDisplayName ?? null,
    labelKey: cheer?.labelKey ?? `dashboard.chat.event.kind.${kind}`,
    verbKey: cheer?.verbKey ?? `dashboard.chat.event.verb.${kind}`,
  };
}

// A line someone wrote in chat, a cheer included; an event line is not one.
export function isChatMessage(line: ChatLine): boolean {
  return isCheerMessage(line) || chatEventOf(line) === null;
}

// What a screen reader hears of a new line: who said what. A line without words of its own is only counted, and
// so is one that is held or removed: nobody has to listen to what the chat may not see.
export function spokenLine(line: ChatLine): string | null {
  const withheld = line.attention ?? line.heldStatus ?? line.removed;

  return withheld || line.message === ''
    ? null
    : `${line.displayName}: ${line.message}`;
}
