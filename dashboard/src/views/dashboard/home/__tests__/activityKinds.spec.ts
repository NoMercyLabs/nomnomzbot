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

import { describe, expect, it } from 'vitest';

import { createI18n } from 'vue-i18n';

import type { ActivityEvent } from '@/api/home';
import appWords from '@/i18n/locales/en.json';
import appWordsNl from '@/i18n/locales/nl.json';

import {
  describeActivity,
  type ActivityRowText,
  type ActivityRowView,
} from '../components/activityKinds';
import { parseActivityData, tierOf } from '../components/activityData';

const event = (type: string, data: Record<string, unknown> | string | null): ActivityEvent => ({
  id: 'e',
  type,
  userId: 'u',
  username: 'someone',
  data: typeof data === 'object' && data !== null
    ? JSON.stringify(data)
    : data,
  timestamp: '2026-10-13T10:00:00Z',
  canReplay: true,
  platform: 'twitch',
});

const detailOf = (row: {
  detail: ActivityRowText;
}): { key: string; params?: Record<string, unknown> } =>
  row.detail as { key: string; params?: Record<string, unknown> };

describe('parseActivityData', () => {
  it('reads a JSON object and gives an empty object for null, bad JSON and non-objects', () => {
    expect(parseActivityData('{"bits":50}')).toEqual({ bits: 50 });
    expect(parseActivityData(null)).toEqual({});
    expect(parseActivityData('not json')).toEqual({});
    expect(parseActivityData('[1,2]')).toEqual({});
    expect(parseActivityData('"x"')).toEqual({});
  });
});

describe('tierOf', () => {
  it('turns every tier spelling the server writes into one label', () => {
    expect(tierOf('1000')).toBe('1');
    expect(tierOf('Tier 2')).toBe('2');
    expect(tierOf('3')).toBe('3');
    expect(tierOf('Prime')).toBe('Prime');
    expect(tierOf(undefined)).toBeNull();
  });
});

describe('describeActivity', () => {
  it('describes a sub that ended: gift or not, with its tier', () => {
    const gift = describeActivity(
      event('channel.subscription.end', { tier: '1000', isGift: true }),
    );

    expect(detailOf(gift)).toEqual({
      key: 'dashboard.home.activity.detail.giftSubEnded',
      params: { tier: '1' },
    });

    const plain = describeActivity(
      event('channel.subscription.end', { userDisplayName: 'night', tier: '2000' }),
    );

    expect(detailOf(plain).key).toBe('dashboard.home.activity.detail.subEnded');
  });

  it('leads an outgoing raid with "You raided" before the target and puts the party size in the detail', () => {
    const row = describeActivity(event('channel.raid.out', { user: 'JeroenLabs', viewers: '16' }));

    expect(row.lead).toEqual({ key: 'dashboard.home.activity.detail.youRaided' });
    expect(row.actor).toBe('JeroenLabs');
    expect(row.title).toBeNull();

    expect(detailOf(row)).toEqual({
      key: 'dashboard.home.activity.detail.wentAlong',
      params: { count: 16 },
    });
  });

  it('reads a starting raid as "Raid to <target> starting" with the party size', () => {
    const row = describeActivity(event('channel.raid.start', { user: 'JeroenLabs', viewers: '16' }));

    expect(row.lead).toEqual({ key: 'dashboard.home.activity.detail.raidTo' });
    expect(row.title).toEqual({ key: 'dashboard.home.activity.detail.raidStarting' });
    expect(row.actor).toBe('JeroenLabs');

    expect(detailOf(row)).toEqual({
      key: 'dashboard.home.activity.detail.viewerCount',
      params: { count: 16 },
    });
  });

  it('reads an incoming raid as "<raider> raided you" with the viewer count from both writer shapes', () => {
    const projection = describeActivity(
      event('channel.raid', { fromDisplayName: 'CptTree', viewerCount: 6 }),
    );
    const handler = describeActivity(event('channel.raid', { user: 'CptTree', viewers: '6' }));

    for (const row of [projection, handler]) {
      expect(row.lead).toBeNull();
      expect(row.actor).toBe('CptTree');
      expect(row.title).toEqual({ key: 'dashboard.home.activity.detail.raidedYou' });

      expect(detailOf(row)).toEqual({
        key: 'dashboard.home.activity.detail.viewerCount',
        params: { count: 6 },
      });
    }
  });

  it.each([
    [
      'youtube',
      { bits: 550, amountDisplay: '$5.50' },
      'Sent a Super Chat of $5.50',
      'Stuurde een Super Chat van $5.50',
    ],
    [
      'youtube',
      {
        bits: 550,
        amountDisplay: '$5.50',
        imageUrl: 'https://i.ytimg.com/s.png',
      },
      'Sent a Super Sticker of $5.50',
      'Stuurde een Super Sticker van $5.50',
    ],
    ['youtube', { bits: 550 }, 'Sent a Super Chat', 'Stuurde een Super Chat'],
    ['kick', { bits: 100 }, 'Sent 100 Kicks', 'Stuurde 100 Kicks'],
    ['kick', { bits: 1 }, 'Sent 1 Kick', 'Stuurde 1 Kick'],
    ['twitch', { bits: 250 }, 'Cheered 250 Bits', 'Cheerde 250 Bits'],
  ])('names a %s cheer %o the way that platform does', (platform, data, english, dutch) => {
    const words = createI18n({
      legacy: false,
      locale: 'en',
      messages: { en: appWords, nl: appWordsNl },
    });
    const row = describeActivity({ ...event('channel.cheer', data), platform });
    const detail = detailOf(row);

    expect(words.global.t(detail.key, detail.params ?? {})).toBe(english);
    words.global.locale.value = 'nl';
    expect(words.global.t(detail.key, detail.params ?? {})).toBe(dutch);
  });

  it('reads bits, gift counts and months from the data', () => {
    const cheer = describeActivity(event('channel.cheer', { bits: 250 }));
    const gift = describeActivity(
      event('channel.subscription.gift', { giftCount: 5, tier: '1000' }),
    );
    const resub = describeActivity(
      event('channel.subscription.message', { tier: '1000', cumulativeMonths: 7 }),
    );

    expect(detailOf(cheer).params).toEqual({ count: 250 });
    expect(detailOf(gift).params).toEqual({ count: 5, tier: '1' });
    expect(detailOf(resub).params).toEqual({ tier: '1', months: 7 });
  });

  it('tells a resub apart from a new sub and names a pending YouTube shoutout', () => {
    const data = { tier: '1000' };

    const sub = describeActivity(event('channel.subscribe', data));
    const resub = describeActivity(event('channel.subscription.message', data));

    expect(detailOf(sub).key).toBe(
      'dashboard.home.activity.detail.subscribed',
    );

    expect(detailOf(resub).key).toBe(
      'dashboard.home.activity.detail.resubscribed',
    );

    const pending = describeActivity(
      event('bot.shoutout.auto-pending.youtube', { DisplayName: 'night' }),
    );

    expect(detailOf(pending).key).toBe('dashboard.home.activity.type.bot_shoutout_auto_pending');

    expect(pending.title).toEqual({
      key: 'dashboard.home.activity.detail.person',
      params: { name: 'night' },
    });
  });

  it('falls back to the plain label when the data lacks the detail', () => {
    const row = describeActivity(event('channel.cheer', null));

    expect(row.detail).toEqual({ key: 'dashboard.home.activity.type.channel_cheer' });
  });

  it('gives every known type an icon and never a dotted raw type for an unknown one', () => {
    const known: string[] = [
      'channel.follow',
      'channel.subscribe',
      'channel.subscription.message',
      'channel.subscription.gift',
      'channel.subscription.gift.received',
      'channel.subscription.end',
      'channel.cheer',
      'channel.raid',
      'channel.raid.out',
      'channel.raid.start',
      'channel.channel_points_custom_reward_redemption.add',
      'channel.ban',
      'channel.unban',
      'channel.timeout',
      'channel.moderator.add',
      'channel.moderator.remove',
      'channel.hype_train.begin',
      'channel.hype_train.end',
      'channel.poll.begin',
      'channel.poll.end',
      'channel.prediction.begin',
      'channel.prediction.lock',
      'channel.prediction.end',
      'channel.ad_break.begin',
      'engagement.first_time_chatter',
      'engagement.returning_chatter',
      'engagement.watch_streak',
      'engagement.modiversary',
      'bot.shoutout.pending',
      'bot.shoutout.auto-pending',
      'bot.shoutout.native-attempt',
      'bot.shoutout.sent',
      'channel.shoutout.create',
      'channel.shoutout.receive',
      'channel.vip.add',
      'channel.vip.remove',
      'supporter.tip',
      'supporter.membership',
      'supporter.merch',
      'supporter.charity',
      'voice.trigger_fired',
    ];

    for (const type of known) {
      const row: ActivityRowView = describeActivity(event(type, null));

      expect({
        type,
        hasIcon: Boolean(row.icon),
        key: row.detail.key,
      }).toEqual({
        type,
        hasIcon: true,
        key: `dashboard.home.activity.type.${type.replace(/[.-]/g, '_').replace('channel_channel_points_custom_reward_redemption_add', 'channel_redemption')}`,
      });
    }

    const unknown = describeActivity(event('channel.something.new', null));

    expect(unknown.icon).toBeTruthy();
    expect(unknown.detail).toEqual({ key: 'dashboard.home.activity.type.other' });
  });
});
