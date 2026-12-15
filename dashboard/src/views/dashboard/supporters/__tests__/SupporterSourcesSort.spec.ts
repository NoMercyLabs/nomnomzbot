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
import SupporterSourcesView from '../SupporterSourcesView.vue';

const stored = [
  {
    sourceKey: 'tipeee',
    connectionMode: 'socket',
    hasSecret: true,
    isEnabled: false,
    status: 'idle',
  },
  {
    sourceKey: 'kofi',
    connectionMode: 'webhook',
    hasSecret: true,
    isEnabled: true,
    status: 'idle',
  },
];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => ({
      data: { data: path.includes('/supporters/connections')
        ? stored
        : [] },
      response: { status: 200, ok: true },
    }),
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (): boolean => false,
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

function noRetryClient(): QueryClient {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

async function order(sort: object | null): Promise<string[]> {
  localStorage.clear();

  if (sort !== null) {
    localStorage.setItem('nnz.supporter-sources.sort', JSON.stringify(sort));
  }

  mounted = mount(SupporterSourcesView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        [VueQueryPlugin, { queryClient: noRetryClient() }],
      ],
    },
  });

  await flushPromises();

  return [...document.body.querySelectorAll<HTMLElement>('[data-source]')].map(
    (row) => row.dataset.source ?? '',
  );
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
});

describe('the supporter sources sort', () => {
  it('opens A to Z by the name a person reads', async () => {
    const keys = await order(null);
    const names = keys.map((key) => i18n.global.t(`dashboard.supporters.connections.sources.${key}`));

    expect(names).toEqual([...names].sort((a, b) => a.localeCompare(b)));
    expect(keys).toHaveLength(11);
  });

  it('sorts Z to A when the name order is flipped', async () => {
    const keys = await order({ key: 'name', direction: 'desc' });
    const names = keys.map((key) => i18n.global.t(`dashboard.supporters.connections.sources.${key}`));

    expect(names).toEqual([...names].sort((a, b) => b.localeCompare(a)));
  });

  it('puts the source in use first, then the paused one, then the rest, by status', async () => {
    const keys = await order({ key: 'status', direction: 'asc' });

    expect(keys.slice(0, 2)).toEqual(['kofi', 'tipeee']);
  });
});
