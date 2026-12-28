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

import type { Component } from 'vue';

import type { ActivityEvent } from '@/api/home';
import { cheerWords } from '@/lib/cheer';

import BirthdayCake from '~icons/nnz/birthday-cake';
import ChatBubble from '~icons/nnz/chat-bubble';
import Diamond from '~icons/nnz/diamond';
import Fire from '~icons/nnz/fire';
import Flag from '~icons/nnz/flag';
import GiftCard from '~icons/nnz/gift-card';
import Hammer from '~icons/nnz/hammer';
import HeartBroken from '~icons/nnz/heart-broken';
import LiveStream from '~icons/nnz/live-stream';
import Megaphone from '~icons/nnz/megaphone';
import Moderator from '~icons/nnz/moderator';
import PaperPlaneSend from '~icons/nnz/paper-plane-send';
import PresentationChart from '~icons/nnz/presentation-chart';
import RightHandGiveLove from '~icons/nnz/right-hand-give-love';
import Rocket from '~icons/nnz/rocket';
import Star from '~icons/nnz/star';
import SwordsCrossing from '~icons/nnz/swords-crossing';
import Ticket from '~icons/nnz/ticket';
import Timer from '~icons/nnz/timer';
import Trophy from '~icons/nnz/trophy';
import UserAdd from '~icons/nnz/user-add';
import UserRemove from '~icons/nnz/user-remove';
import Wave from '~icons/nnz/wave';

import {
  parseActivityData,
  pickCount,
  pickNestedText,
  pickText,
  tierOf,
  type ActivityData,
} from './activityData';

// Text for the panel to translate: an i18n key with optional params.
export type ActivityRowText = { key: string; params?: Record<string, string | number> };

export type ActivityRowView = {
  icon: Component;
  // The person named in the data, for when the server sent no username.
  actor: string | null;
  // Words that come before the actor's name: "You raided" + name.
  lead: ActivityRowText | null;
  // Words that come after the actor's name: name + "raided you".
  title: ActivityRowText | null;
  detail: ActivityRowText;
};

type Describe = (data: ActivityData, platform: string) => {
  lead?: ActivityRowText;
  title?: ActivityRowText;
  detail: ActivityRowText;
} | null;
type ActivityKind = {
  icon: Component;
  label: string;
  describe?: Describe;
};

const TYPE: string = 'dashboard.home.activity.type.';
const DETAIL: string = 'dashboard.home.activity.detail.';
const detail = (name: string, params?: Record<string, string | number>) => ({
  key: DETAIL + name,
  params,
}) as const satisfies ActivityRowText;

// The server writes the person's name under a different key per event; first one that holds a name wins.
const ACTOR_KEYS = [
  'userDisplayName',
  'targetDisplayName',
  'gifterDisplayName',
  'fromDisplayName',
  'actorDisplay',
  'user',
] as const;

// Where an outgoing raid row stores the channel that is being raided.
const RAID_TARGET_KEYS = ['user', 'targetDisplayName', 'toDisplayName'] as const;

// A shoutout row leads with who was shouted out; the action stays the small line.
const shoutout =
  (label: string, read: (data: ActivityData) => string | null): Describe =>
    (data: ActivityData) => {
      const name = read(data);

      return name === null
        ? null
        : { title: detail('person', { name }), detail: { key: TYPE + label } };
    };

// A new sub and a resub message carry the same data but are different news, so each has its own words.
const subscribed =
  (plain: string, withMonths: string): Describe =>
    (data: ActivityData) => {
      const tier = tierOf(data.tier);

      if (tier === null)
        return null;

      const months = pickCount(data, 'cumulativeMonths', 'months');

      if (months !== null && months > 1)
        return { detail: detail(withMonths, { tier, months }) };

      return { detail: detail(plain, { tier }) };
    };

const KINDS: Record<string, ActivityKind> = {
  'channel.follow': { icon: UserAdd, label: 'channel_follow' },
  'channel.subscribe': {
    icon: Star,
    label: 'channel_subscribe',
    describe: subscribed('subscribed', 'subscribedMonths'),
  },
  'channel.subscription.message': {
    icon: Star,
    label: 'channel_subscription_message',
    describe: subscribed('resubscribed', 'resubscribedMonths'),
  },
  'channel.subscription.gift': {
    icon: GiftCard,
    label: 'channel_subscription_gift',
    describe: (data: ActivityData) => {
      const tier = tierOf(data.tier);
      const count = pickCount(data, 'giftCount', 'count');

      if (tier === null || count === null)
        return null;

      return { detail: detail('gifted', { count, tier }) };
    },
  },
  'channel.subscription.gift.received': {
    icon: GiftCard,
    label: 'channel_subscription_gift_received',
  },
  'channel.subscription.end': {
    icon: HeartBroken,
    label: 'channel_subscription_end',
    describe: (data: ActivityData) => {
      const tier = tierOf(data.tier);

      if (tier === null)
        return null;

      return { detail: detail(data.isGift === true
        ? 'giftSubEnded'
        : 'subEnded', { tier }) };
    },
  },
  'channel.cheer': {
    icon: Diamond,
    label: 'channel_cheer',
    describe: (data: ActivityData, platform: string) => {
      const words = cheerWords({
        platform,
        count: pickCount(data, 'bits'),
        price: pickText(data, 'amountDisplay'),
        sticker: pickText(data, 'imageUrl') !== null,
      });

      return words.rowKey === null
        ? null
        : { detail: { key: words.rowKey, params: words.params } };
    },
  },
  'channel.raid': {
    icon: SwordsCrossing,
    label: 'channel_raid',
    describe: (data: ActivityData) => {
      const count = pickCount(data, 'viewerCount', 'viewers');

      return count === null
        ? null
        : { title: detail('raidedYou'), detail: detail('viewerCount', { count }) };
    },
  },
  // The outgoing rows store the TARGET under `user`; this channel is the raider, so the row says so.
  'channel.raid.out': {
    icon: PaperPlaneSend,
    label: 'channel_raid_out',
    describe: (data: ActivityData) => {
      const name = pickText(data, ...RAID_TARGET_KEYS);
      const count = pickCount(data, 'viewerCount', 'viewers');

      if (name === null || count === null)
        return null;

      return { lead: detail('youRaided'), detail: detail('wentAlong', { count }) };
    },
  },
  'channel.raid.start': {
    icon: PaperPlaneSend,
    label: 'channel_raid_start',
    describe: (data: ActivityData) => {
      const name = pickText(data, ...RAID_TARGET_KEYS);
      const count = pickCount(data, 'viewerCount', 'viewers');

      if (name === null || count === null)
        return null;

      return {
        lead: detail('raidTo'),
        title: detail('raidStarting'),
        detail: detail('viewerCount', { count }),
      };
    },
  },
  'channel.channel_points_custom_reward_redemption.add': {
    icon: Ticket,
    label: 'channel_redemption',
    describe: (data: ActivityData) => {
      const reward = pickText(data, 'rewardTitle', 'reward');

      return reward === null
        ? null
        : { detail: detail('redeemed', { reward }) };
    },
  },
  'channel.ban': { icon: Hammer, label: 'channel_ban' },
  'channel.unban': { icon: UserRemove, label: 'channel_unban' },
  'channel.timeout': {
    icon: Timer,
    label: 'channel_timeout',
    describe: (data: ActivityData) => {
      const seconds = pickCount(data, 'durationSeconds');

      return seconds === null
        ? null
        : { detail: detail('timedOut', { minutes: Math.max(1, Math.round(seconds / 60)) }) };
    },
  },
  'channel.moderator.add': { icon: Moderator, label: 'channel_moderator_add' },
  'channel.moderator.remove': { icon: UserRemove, label: 'channel_moderator_remove' },
  'channel.hype_train.begin': { icon: Rocket, label: 'channel_hype_train_begin' },
  'channel.hype_train.end': { icon: Rocket, label: 'channel_hype_train_end' },
  'channel.poll.begin': { icon: PresentationChart, label: 'channel_poll_begin' },
  'channel.poll.end': { icon: PresentationChart, label: 'channel_poll_end' },
  'channel.prediction.begin': { icon: Trophy, label: 'channel_prediction_begin' },
  'channel.prediction.lock': { icon: Trophy, label: 'channel_prediction_lock' },
  'channel.prediction.end': { icon: Trophy, label: 'channel_prediction_end' },
  'channel.ad_break.begin': { icon: Timer, label: 'channel_ad_break_begin' },
  'channel.hype_train.progress': { icon: Rocket, label: 'channel_hype_train_progress' },
  'channel.channel_points_automatic_reward_redemption.add': {
    icon: Ticket,
    label: 'channel_redemption',
  },
  'channel.power_up': { icon: Ticket, label: 'channel_power_up' },
  'channel.custom_power_up_redemption.add': { icon: Ticket, label: 'channel_power_up' },
  'stream.online': { icon: LiveStream, label: 'stream_online' },
  'stream.offline': { icon: LiveStream, label: 'stream_offline' },
  'channel.goal.begin': { icon: Flag, label: 'channel_goal_begin' },
  'channel.goal.end': { icon: Flag, label: 'channel_goal_end' },
  'channel.charity_campaign.start': {
    icon: RightHandGiveLove,
    label: 'channel_charity_campaign_start',
  },
  'channel.charity_campaign.stop': {
    icon: RightHandGiveLove,
    label: 'channel_charity_campaign_stop',
  },
  'engagement.first_time_chatter': { icon: ChatBubble, label: 'engagement_first_time_chatter' },
  'engagement.returning_chatter': { icon: Wave, label: 'engagement_returning_chatter' },
  'engagement.watch_streak': { icon: Fire, label: 'engagement_watch_streak' },
  'engagement.modiversary': { icon: BirthdayCake, label: 'engagement_modiversary' },
  'bot.shoutout.pending': {
    icon: Megaphone,
    label: 'bot_shoutout_pending',
    describe: shoutout('bot_shoutout_pending', (data: ActivityData) =>
      pickNestedText(data, 'Target', 'DisplayName'),
    ),
  },
  'bot.shoutout.auto-pending': {
    icon: Megaphone,
    label: 'bot_shoutout_auto_pending',
    describe: shoutout('bot_shoutout_auto_pending', (data: ActivityData) =>
      pickText(data, 'DisplayName'),
    ),
  },
  'channel.shoutout.create': {
    icon: Megaphone,
    label: 'channel_shoutout_create',
    describe: shoutout('channel_shoutout_create', (data: ActivityData) =>
      pickText(data, 'toDisplayName'),
    ),
  },
  'channel.shoutout.receive': {
    icon: Megaphone,
    label: 'channel_shoutout_receive',
    describe: shoutout('channel_shoutout_receive', (data: ActivityData) =>
      pickText(data, 'fromBroadcasterDisplayName'),
    ),
  },
  'bot.shoutout.auto-pending.youtube': {
    icon: Megaphone,
    label: 'bot_shoutout_auto_pending',
    describe: shoutout('bot_shoutout_auto_pending', (data: ActivityData) =>
      pickText(data, 'DisplayName'),
    ),
  },
  'bot.shoutout.native-attempt': {
    icon: Megaphone,
    label: 'bot_shoutout_native_attempt',
    describe: shoutout('bot_shoutout_native_attempt', (data: ActivityData) =>
      pickText(data, 'toDisplayName'),
    ),
  },
  'bot.shoutout.sent': {
    icon: Megaphone,
    label: 'bot_shoutout_sent',
    describe: shoutout('bot_shoutout_sent', (data: ActivityData) =>
      pickText(data, 'toDisplayName'),
    ),
  },
  'channel.vip.add': { icon: Star, label: 'channel_vip_add' },
  'channel.vip.remove': { icon: UserRemove, label: 'channel_vip_remove' },
  'supporter.tip': { icon: RightHandGiveLove, label: 'supporter_tip' },
  'supporter.membership': { icon: Star, label: 'supporter_membership' },
  'supporter.merch': { icon: GiftCard, label: 'supporter_merch' },
  'supporter.charity': { icon: RightHandGiveLove, label: 'supporter_charity' },
  'voice.trigger_fired': { icon: Megaphone, label: 'voice_trigger_fired' },
};

const OTHER: ActivityKind = { icon: Megaphone, label: 'other' };

// The icon of an event type, so the chat feed draws an event with the same icon as the activity feed.
export function activityIcon(type: string): Component {
  return (KINDS[type] ?? OTHER).icon;
}

export function describeActivity(event: ActivityEvent) {
  const kind = KINDS[event.type] ?? OTHER;
  const data = parseActivityData(event.data);
  const described: ReturnType<Describe> = kind.describe?.(data, event.platform) ?? null;

  return {
    icon: kind.icon,
    actor: pickText(data, ...ACTOR_KEYS),
    lead: described?.lead ?? null,
    title: described?.title ?? null,
    detail: described?.detail ?? { key: TYPE + kind.label },
  } as const satisfies ActivityRowView;
}
