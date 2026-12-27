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
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';
import { lookup } from '@/lib/array';

import GiveawaysView from '../GiveawaysView.vue';
import en from '../i18n/en.json';

const giveaway = {
  id: 'g1',
  title: 'Keyboard',
  status: 'closed',
  entryCount: 3,
  entryMode: 'keyword',
  keyword: '!enter',
  winnerCount: 1,
  maxEntriesPerUser: 1,
  excludeModerators: false,
  prizeMode: 'announce',
  prizeFromPot: false,
  requires18Plus: false,
  createdAt: '2026-10-15T18:00:00Z',
};

const winner = {
  id: 'w1',
  viewerDisplayName: 'DukaSoft',
  status: 'pending',
  isRedraw: false,
};
const entry = {
  id: 'e1',
  viewerDisplayName: 'Alice',
  ticketCount: 2,
};
const pool = {
  id: 'p1',
  name: 'Steam keys',
  total: 5,
  available: 4,
  assigned: 1,
};

const held = vi.hoisted(() => ({
  keys: [] as string[],
  reads: [] as string[],
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      held.reads.push(path);

      const byPath = {
        '/api/v{version}/giveaways/{id}/winners': [winner],
        '/api/v{version}/giveaways/{id}/entries': [entry],
        '/api/v{version}/giveaways/code-pools': [pool],
      } as const satisfies Record<string, unknown>;

      return {
        data: { data: lookup(byPath, path) ?? [giveaway] },
        response: { status: 200, ok: true },
      };
    },
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  held.keys = [];
  held.reads = [];
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(keys: string[], at = '?giveaway=g1'): Promise<VueWrapper> {
  held.keys = keys;

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/giveaways',
        name: 'dashboard-giveaways',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push(`/app/giveaways${at}`);

  mounted = mount(GiveawaysView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return mounted;
}

describe('GiveawaysView shows only what the person may use', () => {
  it('shows no list, winners, entries, pools or action without any key', async () => {
    const view = await open([]);

    expect(view.find('[data-giveaway-row]').exists()).toBe(false);
    expect(view.find('[data-winner-row]').exists()).toBe(false);
    expect(view.find('[data-entry-row]').exists()).toBe(false);
    expect(view.find('[data-pool-row]').exists()).toBe(false);
    expect(document.body.querySelector('[data-giveaway-new]')).toBeNull();
  });

  it('shows the reads but no write control with giveaways:read alone', async () => {
    const view = await open(['giveaways:read']);

    expect(view.find('[data-giveaway-row]').exists()).toBe(true);
    expect(view.find('[data-winner-row]').exists()).toBe(true);
    expect(view.find('[data-entry-row]').exists()).toBe(true);
    expect(document.body.querySelector('[data-giveaway-new]')).toBeNull();
    expect(view.find('[data-giveaway-action]').exists()).toBe(false);
    expect(view.find('[data-giveaway-editor]').exists()).toBe(true);
    expect(view.find('[data-editor-save]').exists()).toBe(false);
    expect(view.find('[data-editor-delete]').exists()).toBe(false);
    expect(view.find('[data-winner-redraw]').exists()).toBe(false);
    expect(view.find('[data-pool-row]').exists()).toBe(false);
  });

  it('shows every write control with giveaways:write', async () => {
    const view = await open(['giveaways:read', 'giveaways:write']);

    // The create button is the page create button, which may teleport to the frame footer, so ask the document.
    expect(document.body.querySelector('[data-giveaway-new]')).not.toBeNull();
    expect(view.find('[data-giveaway-action]').exists()).toBe(true);
    expect(view.find('[data-editor-save]').exists()).toBe(true);
    expect(view.find('[data-editor-delete]').exists()).toBe(true);
    expect(view.find('[data-winner-redraw]').exists()).toBe(true);
  });

  it('shows the code pools with giveaways:codes:read, without the button that makes one', async () => {
    const view = await open(['giveaways:read', 'giveaways:codes:read'], '?view=pools');

    expect(view.find('[data-pool-row]').exists()).toBe(true);
    expect(document.body.querySelector('[data-pool-new]')).toBeNull();
    expect(held.reads).toContain('/api/v{version}/giveaways/code-pools');
  });

  // A moderator may not read code pools; the read would be refused and show a load error.
  it('never reads the code pools without giveaways:codes:read', async () => {
    await open(['giveaways:read', 'giveaways:write']);

    expect(held.reads).toContain('/api/v{version}/giveaways');
    expect(held.reads).not.toContain('/api/v{version}/giveaways/code-pools');
  });
});
