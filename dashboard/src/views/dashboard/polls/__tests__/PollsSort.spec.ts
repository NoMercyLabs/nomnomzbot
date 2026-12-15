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
import PollsView from '../PollsView.vue';

const option = (id: string, title: string, votes: number) => ({
  id,
  title,
  votes,
  channelPoints: 0,
  sharePercent: 50,
  isWinner: false,
});

function item(id: string, title: string, startedAt: string, totalVotes: number) {
  return {
    id,
    kind: 'poll',
    title,
    status: 'archived',
    startedAt,
    endedAt: null,
    totalVotes,
    options: [option('a', 'A', totalVotes), option('b', 'B', 0)],
  } as const satisfies object;
}

const history = [
  item('p1', 'Banana?', '2026-10-15T10:00:00Z', 20),
  item('p2', 'Apple?', '2026-10-15T12:00:00Z', 5),
  item('p3', 'Cherry?', '2026-10-15T11:00:00Z', 90),
];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => ({
      data: { data: path.endsWith('/history')
        ? history
        : [] },
      response: { status: 200, ok: true },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => key === 'live-ops:polls:read',
  }),
}));

let mounted: VueWrapper | null = null;

function noRetryClient(): QueryClient {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

async function order(sort: object | null): Promise<string[]> {
  localStorage.clear();

  if (sort !== null) {
    localStorage.setItem('nnz.polls-history.sort', JSON.stringify(sort));
  }

  mounted = mount(PollsView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        [VueQueryPlugin, { queryClient: noRetryClient() }],
      ],
    },
  });

  await flushPromises();

  const text = document.body.textContent ?? '';

  return ['Apple?', 'Banana?', 'Cherry?'].sort((a, b) => text.indexOf(a) - text.indexOf(b));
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

describe('the poll history sort', () => {
  it('opens with the newest first', async () => {
    expect(await order(null)).toEqual(['Apple?', 'Cherry?', 'Banana?']);
  });

  it('sorts A to Z by title', async () => {
    expect(await order({ key: 'name', direction: 'asc' })).toEqual(['Apple?', 'Banana?', 'Cherry?']);
  });

  it('sorts by the most votes first', async () => {
    expect(await order({ key: 'votes', direction: 'desc' })).toEqual(['Cherry?', 'Banana?', 'Apple?']);
  });

  it('shows the oldest first when the newest order is flipped', async () => {
    expect(await order({ key: 'created', direction: 'asc' })).toEqual(['Banana?', 'Cherry?', 'Apple?']);
  });
});
