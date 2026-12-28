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

// Stoney 2026-12-22: "i want all events to stand out from a normal chat message so if i don't want to hear
// rewards myself i still see them visually with importance". Each event draws as an event line of its level.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';

import type { ChatLine } from '@/api/chat';
import type { ReviewQueueItem } from '@/api/home';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import appWordsNl from '@/i18n/locales/nl.json';
import { channelEventLine } from '@/realtime/channelEventLines';
import { eventBaseLine, rewardLine } from '@/realtime/redemptionLines';

import { chatDisplayDefaults } from '../chatDisplay';
import { chatEventOf, eventGroups } from '../chatEvents';
import AttentionLine from '../components/AttentionLine.vue';
import EventLine from '../components/EventLine.vue';
import { keepsLine, shownEvent, type ChatEventDisplay } from '../eventDisplay';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import { lineMutedText, lineToneIcon, lineToneLoud, lineToneWash } from '../lineTone';

i18n.global.mergeLocaleMessage('en', appWords);
i18n.global.mergeLocaleMessage('en', en);
i18n.global.mergeLocaleMessage('nl', appWordsNl);
i18n.global.mergeLocaleMessage('nl', nl);

const who = {
  userId: 'u1',
  displayName: 'Supporter',
  username: 'supporter',
  channelId: 'c1',
  timestamp: '2026-12-22T20:00:00Z',
  message: '',
  color: null,
};

const notice = (noticeType: string, fields: Partial<ChatLine>): ChatLine => ({
  ...eventBaseLine(`notice:${noticeType}`, who),
  kind: 'notice',
  noticeType,
  ...fields,
});

type EventData = Record<string, string | number>;

const hubEvent = (type: string, data: EventData, name: string | null = 'Supporter'): ChatLine | null =>
  channelEventLine({
    type,
    broadcasterId: 'c1',
    userId: name && 'u1',
    userDisplayName: name,
    data,
    timestamp: '2026-12-22T20:00:00Z',
  });

const raid = notice('raid', { raidViewerCount: 120 });
const resub = notice('resub', {
  subTier: '1000',
  cumulativeMonths: 14,
  message: 'love the stream',
});
const giftBomb = notice('community_sub_gift', { giftCount: 10, subTier: '1000' });
const cheer: ChatLine = {
  ...eventBaseLine('m-cheer', { ...who, message: 'Cheer500 go go' }),
  kind: 'message',
  isCheer: true,
  bitsAmount: 500,
};
const redemption = rewardLine({
  broadcasterId: 'c1',
  rewardId: 'rw',
  rewardTitle: 'Hydrate',
  redemptionId: 'r1',
  userId: 'u1',
  userDisplayName: 'Supporter',
  cost: 500,
  userInput: null,
  timestamp: '2026-12-22T20:00:00Z',
});
const follow = hubEvent('follow', { displayName: 'Supporter' });
const hypeLevel = hubEvent('hype_train_progress', { level: 3 }, null);
const poll = hubEvent('poll_begin', { title: 'Next game?' });

function mounted(line: ChatLine): VueWrapper {
  const event = chatEventOf(line);

  if (!event)
    throw new Error(`${line.id} is no event`);

  const queries = new QueryClient();
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { render: () => null } }],
  });

  return mount(EventLine, {
    props: {
      line,
      event,
      display: chatDisplayDefaults,
    },
    global: { plugins: [i18n, createPinia(), router, [VueQueryPlugin, { queryClient: queries }]] },
  });
}

const frameClasses = (wrapper: VueWrapper): string[] =>
  wrapper.get('[data-line-frame]').classes();

const amounts = (wrapper: VueWrapper): string[] =>
  wrapper.findAll('[data-event-amount]').map((amount) =>
    amount.text());

describe('event lines: who, what and how much', () => {
  it('a raid names the raider, says raided and sets the viewers apart', () => {
    const wrapper = mounted(raid);

    expect(wrapper.get('[data-line-label]').text()).toBe('Raid');
    expect(wrapper.get('[data-event-verb]').text()).toBe('raided with');
    expect(wrapper.get('p.wrap-anywhere').text()).toMatch(/^Supporter/);
    expect(amounts(wrapper)).toEqual(['120 viewers']);
  });

  it('a resub sets the tier and months apart and keeps the chatter\'s words', () => {
    const wrapper = mounted(resub);

    expect(amounts(wrapper)).toEqual(['Tier 1', '14 months']);
    expect(wrapper.get('[data-event-message]').text()).toBe('love the stream');
  });

  it('an amount never breaks across two rows', () => {
    const classes = mounted(raid).get('[data-event-amount]').classes();

    expect(classes).toContain('whitespace-nowrap');
  });

  it('a gift bomb counts the subs', () => {
    expect(amounts(mounted(giftBomb))).toEqual(['10 Twitch subs', 'Tier 1']);
  });

  it('a cheer message is an event line with its Bits and its words', () => {
    const wrapper = mounted(cheer);

    expect(amounts(wrapper)).toEqual(['500 Bits']);
    expect(wrapper.get('[data-event-message]').text()).toBe('Cheer500 go go');
  });

  it('a redemption names the reward and its cost', () => {
    const wrapper = mounted(redemption);

    expect(wrapper.get('[data-event-title]').text()).toBe('Hydrate');
    expect(amounts(wrapper)).toEqual(['500 points']);
  });

  it('a follow says who followed', () => {
    expect(mounted(follow as ChatLine).get('[data-event-verb]').text()).toBe('followed');
  });

  it('a hype train level up names the level', () => {
    expect(amounts(mounted(hypeLevel as ChatLine))).toEqual(['Level 3']);
  });

  it('a poll shows its question', () => {
    expect(mounted(poll as ChatLine).get('[data-event-title]').text()).toBe('Next game?');
  });

  it.each([
    ['stream_online', { title: 'Late night coding' }, 'Stream started', 'Late night coding'],
    ['stream_offline', {}, 'Stream ended', 'The stream is offline'],
    [
      'goal_begin',
      {
        title: 'New subs',
        currentAmount: 3,
        targetAmount: 50,
      },
      'Goal started',
      'New subs: target 50',
    ],
    [
      'goal_end',
      {
        title: 'New subs',
        currentAmount: 48,
        targetAmount: 50,
      },
      'Goal ended',
      'New subs: reached 48',
    ],
    ['charity_start', { title: 'Clean Water' }, 'Charity campaign started', 'Clean Water'],
    ['charity_stop', { title: 'Clean Water' }, 'Charity campaign ended', 'Clean Water'],
  ])('%s has its own label and words', (type, data: EventData, label, words) => {
    const wrapper = mounted(hubEvent(type, data, null) as ChatLine);

    expect(wrapper.get('[data-line-label]').text()).toBe(label);
    expect(wrapper.get('p.wrap-anywhere').text().replace(/\s+/g, ' ')).toBe(words);
  });
});

describe('event levels', () => {
  it.each([
    [raid, 'loud'],
    [giftBomb, 'loud'],
    [hypeLevel, 'loud'],
    [resub, 'clear'],
    [cheer, 'clear'],
    [redemption, 'clear'],
    [follow, 'quiet'],
    [poll, 'quiet'],
  ])('%#: the line carries its level', (line, level) => {
    expect(mounted(line as ChatLine).get('[data-line-frame]').element.parentElement?.dataset.eventLevel)
      .toBe(level);
  });

  it('a cheer of 1000 Bits is loud', () => {
    expect(chatEventOf({ ...cheer, bitsAmount: 1000 })?.level).toBe('loud');
  });

  it('a loud line has the stronger tint and the ring; a quiet one has neither', () => {
    const loud = frameClasses(mounted(raid));
    const quiet = frameClasses(mounted(follow as ChatLine));

    const loudClasses = lineToneLoud.primary.split(' ');
    const quietClasses = lineToneWash.neutral.split(' ');

    expect(loud).toEqual(expect.arrayContaining(loudClasses));
    expect(quiet).toEqual(expect.arrayContaining(quietClasses));
    expect(quiet).not.toContain('ring-1');
  });

  // Measured on rendered pixels, 2026-12-22: the muted text on a 20% tint fell to 4.27:1 and the raid icon to 2.78:1.
  it('a loud line mixes its muted text toward the text color, and its muted words read that', () => {
    const loud = frameClasses(mounted(raid));
    const clear = frameClasses(mounted(resub));

    expect(loud.some((name) => name.startsWith('[--line-muted:color-mix'))).toBe(true);
    expect(clear.some((name) => name.startsWith('[--line-muted:'))).toBe(false);
    expect(mounted(raid).get('[data-event-verb]').classes()).toContain(lineMutedText);
    expect(mounted(raid).get('time').classes()).toContain(lineMutedText);
  });

  it('the primary icon is mixed toward the text color so it holds 3:1 on the tint', () => {
    expect(lineToneIcon.primary).toContain('color-mix');
  });

  it('a loud and a clear label are semibold; a quiet label is medium', () => {
    expect(mounted(raid).get('[data-line-label]').classes()).toContain('font-semibold');
    expect(mounted(follow as ChatLine).get('[data-line-label]').classes()).toContain('font-medium');
  });
});

const wordsOf = (line: ChatLine | null): string =>
  mounted(line as ChatLine).get('p.wrap-anywhere').text().replace(/\s+/g, ' ');

function inDutch(check: () => void): void {
  i18n.global.locale.value = 'nl';

  try {
    check();
  } finally {
    i18n.global.locale.value = 'en';
  }
}

const gift = { count: 5, tier: '1' } as const;

const platformCheer = (provider: string, data: EventData): ChatLine =>
  channelEventLine({
    type: 'cheer',
    broadcasterId: 'c1',
    userId: 'u1',
    userDisplayName: 'Supporter',
    provider,
    data,
    timestamp: '2026-12-22T20:00:00Z',
  }) as ChatLine;

describe('a cheer is named the way its platform names it', () => {
  it.each([
    [
      'youtube',
      { bits: 550, amountDisplay: '$5.50' },
      'Super Chat',
      'Supporter sent a Super Chat of $5.50',
      'Supporter stuurde een Super Chat van $5.50',
      'loud',
    ],
    [
      'youtube',
      {
        bits: 200,
        amountDisplay: '$2.00',
        imageUrl: 'https://i.ytimg.com/s.png',
      },
      'Super Sticker',
      'Supporter sent a Super Sticker of $2.00',
      'Supporter stuurde een Super Sticker van $2.00',
      'loud',
    ],
    [
      'youtube',
      { bits: 100 },
      'Super Chat',
      'Supporter sent a Super Chat',
      'Supporter stuurde een Super Chat',
      'loud',
    ],
    [
      'kick',
      { bits: 1500 },
      'Kicks',
      'Supporter sent 1500 Kicks',
      'Supporter stuurde 1500 Kicks',
      'clear',
    ],
    [
      'twitch',
      { bits: 999 },
      'Cheer',
      'Supporter cheered 999 Bits',
      'Supporter cheerde 999 Bits',
      'clear',
    ],
  ])('%s %o', (provider, data: EventData, label, english, dutch, level) => {
    const line = platformCheer(provider, data);
    const wrapper = mounted(line);

    expect(wrapper.get('[data-line-label]').text()).toBe(label);
    expect(wrapper.get('[data-event-level]').attributes('data-event-level')).toBe(level);
    expect(wordsOf(line)).toBe(english);

    inDutch(() => {
      expect(wordsOf(line)).toBe(dutch);
    });
  });
});

describe('an event whose person is anonymous or was erased', () => {
  it.each([
    ['gift', gift],
    ['cheer', { amount: 500 }],
    ['subscription', { tier: '1' }],
    ['resub', { tier: '1', months: 3 }],
    ['raid', { amount: 20 }],
    ['follow', {}],
    ['shoutout_received', { amount: 20 }],
  ])('%s starts with a translated name', (type, data: EventData) => {
    const unnamed = hubEvent(type, data, null);
    const named = { ...hubEvent(type, data, 'Anonymous') as ChatLine, userId: '' };

    expect(wordsOf(unnamed)).toMatch(/^Someone anonymous/);
    expect(wordsOf(named)).toMatch(/^Someone anonymous/);

    inDutch(() => {
      expect(wordsOf(unnamed)).toMatch(/^Iemand anoniem/);
    });
  });

  it('a gift from Twitch\'s stand-in account names no account and opens no profile', () => {
    const line = {
      ...giftBomb,
      username: 'ananonymousgifter',
      displayName: 'AnAnonymousGifter',
    } as const satisfies ChatLine;

    expect(wordsOf(line)).toMatch(/^Someone anonymous/);
    expect(mounted(line).find('[data-user]').exists()).toBe(false);
  });

  it('the name of a Kick supporter opens the Kick person', () => {
    const name = mounted({ ...giftBomb, provider: 'kick' }).get('[data-user="u1"]');

    expect(name.attributes('data-user-platform')).toBe('kick');
  });

  it('a reward starts with a translated name', () => {
    expect(wordsOf({
      ...redemption,
      userId: '',
      displayName: 'Anonymous',
    }))
      .toBe('Someone anonymous redeemed Hydrate for 500 points');
  });

  it('a person who is really named Anonymous keeps the name', () => {
    expect(wordsOf(hubEvent('follow', {}, 'Anonymous'))).toMatch(/^Anonymous/);
  });
});

describe('the words of a reward line', () => {
  it('follow the word order of the language', () => {
    expect(wordsOf(redemption)).toBe('Supporter redeemed Hydrate for 500 points');

    inDutch(() => {
      expect(wordsOf(redemption)).toBe('Supporter wisselde Hydrate in voor 500 punten');
    });
  });
});

describe('the amounts of an event line', () => {
  it.each([
    [
      'resub',
      { tier: '1', months: 14 },
      /[^,:] Tier 1, 14 months$/,
      /[^,:] Tier 1, 14 maanden$/,
    ],
    ['gift', gift, /[^,:] 5 Twitch subs, Tier 1$/, /[^,:] 5 Twitch-subs, Tier 1$/],
    ['subscription', { tier: '1' }, /[^,:] Tier 1$/, /[^,:] Tier 1$/],
    [
      'goal_begin',
      { title: 'New subs', targetAmount: 50 },
      /^New subs: target 50$/,
      /^New subs: streefgetal 50$/,
    ],
    [
      'goal_end',
      { title: 'New subs', currentAmount: 48 },
      /^New subs: reached 48$/,
      /^New subs: 48 bereikt$/,
    ],
    ['poll_begin', { title: 'Next game?' }, /^Next game\?$/, /^Next game\?$/],
  ])('%s has a separator between its facts and none at the ends', (type, data: EventData, english, dutch) => {
    const name = 'title' in data
      ? null
      : 'Supporter';

    const line = hubEvent(type, data, name);

    expect(wordsOf(line)).toMatch(english);

    inDutch(() => {
      expect(wordsOf(line)).toMatch(dutch);
    });
  });
});

describe('the shape of an event line', () => {
  it.each([
    ['a raid', raid],
    ['a redemption', redemption],
  ])('%s fills its rows and leaves no word alone on the last one', (_name, line) => {
    const words = mounted(line).get('[data-event-words]');

    expect(words.classes()).toEqual(expect.arrayContaining(['block', 'text-pretty']));
  });

  // Stoney 2026-12-24: "it's not using the users color".
  it.each([
    ['a raid', raid],
    ['a redemption', redemption],
  ])('%s draws the name in the color of the person', (_name, line) => {
    const name = mounted({ ...line, color: '#9ACD32' }).get('[data-event-words] [data-slot="user-name"]');

    expect(name.attributes('style')).toContain('color');
  });

  it.each([
    ['loud', raid],
    ['quiet', follow],
  ])('the icon of a %s line stands in the same box, so every header starts at one edge', (_level, line) => {
    const box = mounted(line as ChatLine).get('[data-line-header] [data-header-icon]');

    expect(box.classes()).toEqual(expect.arrayContaining(['size-5', 'flex-none', 'justify-center']));
  });
});

describe('an event with no person', () => {
  it('starts with a capital in each language', () => {
    expect(wordsOf(hypeLevel)).toBe('Level 3');

    inDutch(() => {
      expect(wordsOf(hypeLevel)).toBe('Niveau 3');
    });
  });

  it('starts at the line\'s edge, with no gap where a name would be', () => {
    const classes = mounted(poll as ChatLine).get('[data-event-title]').classes();

    expect(classes.filter((name) =>
      name.startsWith('ms-'))).toEqual([]);
  });
});

describe('a held message among events', () => {
  const held = {
    id: 'q1',
    source: 'automod',
    status: 'pending',
    targetTwitchUserId: 'u1',
    targetUsernameSnapshot: 'Held',
    messageContentSnapshot: 'held for review',
    autoModCategory: 'aggression',
    createdAt: '2026-12-22T20:00:00Z',
  } as const satisfies ReviewQueueItem;

  const attention = (status: string): VueWrapper =>
    mount(AttentionLine, {
      props: {
        item: { ...held, status },
        display: chatDisplayDefaults,
        canResolve: true,
      },
      global: { plugins: [i18n, createPinia()] },
    });

  it('an open item takes the loud tint and ring, so it outranks every event', () => {
    const loudClasses = lineToneLoud.warning.split(' ');

    expect(frameClasses(attention('pending'))).toEqual(expect.arrayContaining(loudClasses));
  });

  it('a resolved item drops back to a plain line', () => {
    expect(frameClasses(attention('allowed'))).not.toContain('ring-1');
  });
});

describe('event switches', () => {
  const lines = [raid, resub, giftBomb, cheer, redemption, follow, hypeLevel, poll] as ChatLine[];
  const allOn = { show: true, hidden: [] } as const satisfies ChatEventDisplay;
  const eventsOff = { show: false, hidden: [] } as const satisfies ChatEventDisplay;
  const everyGroupOff = { show: true, hidden: eventGroups } as const satisfies ChatEventDisplay;

  it('every line draws as an event while events are on', () => {
    expect(lines.filter((line) =>
      shownEvent(line, allOn) !== null)).toHaveLength(lines.length);
  });

  it('a group switched off draws none of its lines as events and drops the hub-only ones', () => {
    const noFollows = { show: true, hidden: ['follows'] } as const satisfies ChatEventDisplay;

    expect(shownEvent(follow as ChatLine, noFollows)).toBeNull();
    expect(keepsLine(follow as ChatLine, noFollows)).toBe(false);
    expect(shownEvent(raid, noFollows)?.kind).toBe('raid');
  });

  it.each([
    ['events off', eventsOff],
    ['every group off', everyGroupOff],
  ])('%s: the feed is the old feed, drawn the old way', (_name, display) => {
    const kept = lines.filter((line) =>
      keepsLine(line, display));

    expect(kept).toEqual([raid, resub, giftBomb, cheer, redemption]);

    expect(kept.filter((line) =>
      shownEvent(line, display) !== null)).toEqual([]);
  });
});
