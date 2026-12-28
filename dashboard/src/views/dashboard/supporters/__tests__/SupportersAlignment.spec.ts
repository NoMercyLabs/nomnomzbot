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

function event(id: string, type: string, username: string, data: object) {
  return {
    id,
    type,
    userId: `guid-${username}`,
    twitchUserId: `u-${username}`,
    color: '#FF4500',
    username,
    data: JSON.stringify(data),
    timestamp: '2026-10-15T12:00:00Z',
  } as const satisfies object;
}

// What the member count read answers; null is "the bot cannot read the YouTube members".
let memberCount: number | null = null;
// The Super Chats a test adds to the recent activity.
let superChats: object[] = [];

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => key === 'dashboard:read',
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/layout/UserName.vue', () => ({
  default: { template: '<span />' },
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: {
        data: path.endsWith('/members/count')
          ? { count: memberCount }
          : [
              event('1', 'channel.subscribe', 'plain', { tier: '1000' }),
              event('2', 'channel.subscribe', 'gifted', { tier: '1000', isGift: true }),
              event('3', 'channel.cheer', 'cheerer', { bits: 200 }),
              ...superChats,
            ],
      },
      response: { status: 200, ok: true },
    }),
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

describe('a Super Chat among the cheers', () => {
  afterEach(() => {
    superChats = [];
  });

  it('shows its price and adds no cents to the Bits cheered', async () => {
    superChats = [
      {
        ...event('4', 'channel.cheer', 'fan', { bits: 550, amountDisplay: '$5.50' }),
        platform: 'youtube',
      },
    ];

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    mounted = mount(SupportersView, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();

    const bitsTile = mounted
      .findAll('[data-slot="stat-tile"]')
      .find((tile) => tile.text().includes('Bits cheered'));

    expect(bitsTile?.text()).toContain('200');
    expect(bitsTile?.text()).not.toContain('750');
    expect(mounted.text()).toContain('Sent a Super Chat of $5.50');
    expect(mounted.text()).not.toContain('550');
    expect(mounted.findAll('[role="img"][aria-label="Super Chat"]')).toHaveLength(1);
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

// Stoney, 2026-11-10: "all those features we have from twitch to match". The YouTube member count sits beside
// the Twitch subscriber count, and only when the bot could read it.
describe('the YouTube members tile', () => {
  const tiles = async (): Promise<string[]> => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    mounted = mount(SupportersView, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();

    return mounted.findAll('[data-slot="stat-tile"]').map((tile) => tile.text());
  };

  afterEach(() => {
    memberCount = null;
  });

  it('shows the member count the bot read from YouTube', async () => {
    memberCount = 17;

    const shown = await tiles();

    expect(shown).toHaveLength(4);
    expect(shown.find((tile) => tile.includes('YouTube members'))).toContain('17');
    expect(mounted!.find('[data-slot="stat-strip"]').classes()).toContain('max-sm:grid-cols-2!');
  });

  it('is left out when the bot could not read the members, never shown as 0', async () => {
    expect((await tiles()).some((tile) => tile.includes('YouTube members'))).toBe(false);
  });
});

describe('the sub list rows', () => {
  it('reserve the same leading slot with and without a gift icon, so the text columns line up', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    mounted = mount(SupportersView, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();

    const subsPanel = mounted.findAll('[data-slot="panel-card"]')[0];
    const rows = subsPanel?.findAll('[data-slot="summary-row-body"]') ?? [];
    const leading = rows.map((row) => row.element.firstElementChild);

    expect(rows.length).toBeGreaterThanOrEqual(2);

    for (const first of leading) {
      expect(first?.getAttribute('data-slot')).not.toBe('summary-row-text');
      expect(first?.classList.contains('size-5')).toBe(true);
    }

    expect(subsPanel?.findAll('[role="img"]')).toHaveLength(2);
  });
});

describe('the cheers list rows', () => {
  it('carry the cheer kind icon with an accessible label', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    mounted = mount(SupportersView, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();

    const marks = mounted.findAll('[role="img"][aria-label="Cheer"]');

    expect(marks).toHaveLength(1);
    expect(marks[0]?.classes()).toContain('size-5');
  });
});

describe('the stat strip on a phone', () => {
  it('keeps the three tiles in one compact row instead of three full-width cards', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

    mounted = mount(SupportersView, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();

    const strip = mounted.find('[data-slot="stat-strip"]');
    const tiles = strip.findAll('[data-slot="stat-tile"]');

    expect(tiles).toHaveLength(3);
    expect(strip.classes()).toContain('max-sm:grid-cols-3!');

    for (const tile of tiles) {
      expect(tile.classes()).toContain('max-sm:p-3!');
    }
  });
});
