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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import SupportersView from '../SupportersView.vue';

const names = ['Amy', 'Bob', 'Cat'];

function activity(id: string, type: string, username: string, timestamp: string, data: object) {
  return {
    id,
    type,
    userId: `guid-${username}`,
    twitchUserId: `u-${username}`,
    color: '#FF4500',
    username,
    data: JSON.stringify(data),
    timestamp,
  } as const satisfies object;
}

function tip(id: string, name: string, amountMinor: number, receivedAt: string) {
  return {
    id,
    sourceKey: 'kofi',
    kind: 'tip',
    supporterDisplayName: name,
    amountMinor,
    currency: 'USD',
    receivedAt,
  } as const satisfies object;
}

const feed = [
  activity('s1', 'channel.subscribe', 'Bob', '2026-10-15T10:00:00Z', { tier: '1000' }),
  activity('s2', 'channel.subscribe', 'Amy', '2026-10-15T12:00:00Z', { tier: '1000' }),
  activity('s3', 'channel.subscribe', 'Cat', '2026-10-15T11:00:00Z', { tier: '1000' }),
  activity('c1', 'channel.cheer', 'Bob', '2026-10-15T10:00:00Z', { bits: 100 }),
  activity('c2', 'channel.cheer', 'Amy', '2026-10-15T12:00:00Z', { bits: 500 }),
  activity('c3', 'channel.cheer', 'Cat', '2026-10-15T11:00:00Z', { bits: 300 }),
];

const tips = [
  tip('t1', 'Bob', 500, '2026-10-15T10:00:00Z'),
  tip('t2', 'Amy', 100, '2026-10-15T12:00:00Z'),
  tip('t3', 'Cat', 300, '2026-10-15T11:00:00Z'),
];

const twoCurrencies = [
  tip('t1', 'Bob', 500, '2026-10-15T10:00:00Z'),
  { ...tip('t2', 'Amy', 900, '2026-10-15T12:00:00Z'), currency: 'JPY' },
  tip('t3', 'Cat', 1000, '2026-10-15T11:00:00Z'),
];

let shownTips: object[] = tips;
let shownFeed: object[] = feed;

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => key === 'dashboard:read' || key === 'supporters:read',
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/layout/UserName.vue', () => ({
  default: { props: ['name'], template: '<span>{{ name }}</span>' },
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => {
      let data: unknown = [];

      if (path.includes('/supporters/events')) {
        data = shownTips;
      } else if (path.includes('/activity')) {
        data = shownFeed;
      }

      return { data: { data }, response: { status: 200, ok: true } };
    },
  },
}));

let mounted: VueWrapper | null = null;

async function order(listId: string, panel: number, sort: object | null): Promise<string[]> {
  localStorage.clear();

  if (sort !== null) {
    localStorage.setItem(`nnz.${listId}.sort`, JSON.stringify(sort));
  }

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(SupportersView, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  const rows = mounted
    .findAll('[data-slot="panel-card"]')[panel]!
    .findAll('[data-slot="summary-row-body"]')
    .map((row) => row.text());

  return rows.map((text) => names.find((name) => text.includes(name)) ?? '');
}

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  localStorage.clear();
  shownTips = tips;
  shownFeed = feed;
});

describe('the subscriptions sort', () => {
  it('opens with the newest first', async () => {
    expect(await order('supporters-subscriptions', 0, null)).toEqual(['Amy', 'Cat', 'Bob']);
  });

  it('sorts A to Z by name', async () => {
    expect(await order('supporters-subscriptions', 0, { key: 'name', direction: 'asc' })).toEqual(['Amy', 'Bob', 'Cat']);
  });

  it('shows the oldest first when the newest order is flipped', async () => {
    expect(await order('supporters-subscriptions', 0, { key: 'created', direction: 'asc' })).toEqual(['Bob', 'Cat', 'Amy']);
  });
});

describe('the cheers sort', () => {
  it('sorts by the most bits first', async () => {
    expect(await order('supporters-cheers', 1, { key: 'amount', direction: 'desc' })).toEqual(['Amy', 'Cat', 'Bob']);
  });

  it('sorts A to Z by name', async () => {
    expect(await order('supporters-cheers', 1, { key: 'name', direction: 'asc' })).toEqual(['Amy', 'Bob', 'Cat']);
  });

  it('sorts by the newest first', async () => {
    expect(await order('supporters-cheers', 1, { key: 'created', direction: 'desc' })).toEqual(['Amy', 'Cat', 'Bob']);
  });
});

describe('the cheers amount', () => {
  it('names bits, Kicks and a Super Chat each by what it is', async () => {
    shownFeed = [
      activity('c1', 'channel.cheer', 'Bob', '2026-10-15T12:00:00Z', { bits: 100 }),
      {
        ...activity('c2', 'channel.cheer', 'Amy', '2026-10-15T11:00:00Z', { bits: 250 }),
        platform: 'kick',
      },
      {
        ...activity('c3', 'channel.cheer', 'Cat', '2026-10-15T10:00:00Z', { bits: 550 }),
        platform: 'youtube',
      },
    ];

    await order('supporters-cheers', 1, null);

    const details = mounted
      ?.findAll('[data-slot="panel-card"]')[1]
      ?.findAll('[data-slot="summary-row-body"]')
      .map((row) => row.text());

    expect(details).toEqual([
      expect.stringContaining('100 bits'),
      expect.stringContaining('250 Kicks'),
      expect.stringContaining('Super Chat'),
    ]);
  });
});

describe('the tips sort', () => {
  it('sorts by the largest amount first', async () => {
    expect(await order('supporters-tips', 3, { key: 'amount', direction: 'desc' })).toEqual(['Bob', 'Cat', 'Amy']);
  });

  it('keeps each currency together when sorting by amount, in both directions', async () => {
    shownTips = twoCurrencies;

    expect(await order('supporters-tips', 3, { key: 'amount', direction: 'desc' })).toEqual(['Amy', 'Cat', 'Bob']);

    mounted?.unmount();
    expect(await order('supporters-tips', 3, { key: 'amount', direction: 'asc' })).toEqual(['Amy', 'Bob', 'Cat']);
  });

  it('sorts A to Z by name', async () => {
    expect(await order('supporters-tips', 3, { key: 'name', direction: 'asc' })).toEqual(['Amy', 'Bob', 'Cat']);
  });

  it('sorts by the newest first', async () => {
    expect(await order('supporters-tips', 3, { key: 'created', direction: 'desc' })).toEqual(['Amy', 'Cat', 'Bob']);
  });
});
