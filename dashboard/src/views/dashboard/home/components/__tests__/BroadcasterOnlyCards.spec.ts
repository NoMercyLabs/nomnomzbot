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

import en from '../../i18n/en.json';
import PollDialog from '../PollDialog.vue';
import PredictionDialog from '../PredictionDialog.vue';
import QuickActionsPanel from '../QuickActionsPanel.vue';

const LINE: string = 'Only the broadcaster can use this. Ask them to sign in.';

const BROADCASTER_KEYS: string[] = [
  'live-ops:ads:read',
  'live-ops:ads:write',
  'live-ops:polls:read',
  'live-ops:polls:write',
  'live-ops:predictions:read',
  'live-ops:predictions:write',
  'timers:read',
];

const MODERATOR_KEYS: string[] = ['timers:read'];

const access = vi.hoisted(() => ({ held: [] as string[] }));

vi.mock('@/api/client', () => ({
  client: { use: () => undefined, GET: async () => ({ data: { data: [] } }) },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => access.held.includes(key),
  }),
}));

function query<T>(data: T) {
  return {
    data: ref(data),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
  };
}

vi.mock('@/api/liveOps', async (importOriginal) => ({
  ...(await importOriginal<object>()),
  usePolls: () => query([]),
  usePredictions: () => query([]),
  useTimers: () => query([]),
}));

vi.mock('@/api/music', () => ({
  useMusicQueue: () => query({ queue: [] }),
}));

vi.mock('@/api/stream', () => ({
  useAdSchedule: () => query(null),
  useSnoozeAd: () => ({ mutate: () => undefined, isPending: ref(false) }),
}));

vi.mock('vue-router', () => ({
  useRouter: () => ({ hasRoute: () => false }),
  RouterLink: { template: '<a><slot /></a>' },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function mountCard(
  component: typeof QuickActionsPanel | typeof PollDialog | typeof PredictionDialog,
  props: Record<string, unknown>,
): Promise<void> {
  mounted = mount(component, {
    attachTo: document.body,
    props,
    global: {
      plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]],
      stubs: { ShoutoutSuggestions: true, TimersDialog: true },
    },
  });

  await flushPromises();
}

const lines = (): HTMLElement[] =>
  Array.from(document.querySelectorAll<HTMLElement>('[data-broadcaster-only]'));

describe('Home cards for broadcaster-only features', () => {
  it('QuickActionsPanel tells a moderator in plain words and keeps no empty ad or poll row', async () => {
    access.held = MODERATOR_KEYS;
    await mountCard(QuickActionsPanel, {});

    expect(lines()).toHaveLength(1);
    expect(lines()[0]?.textContent?.trim()).toBe(LINE);
    expect(document.querySelector('[data-quick-row="ad"]')).toBeNull();
    expect(document.querySelector('[data-quick-row="poll"]')).toBeNull();
  });

  it('QuickActionsPanel is unchanged for the broadcaster', async () => {
    access.held = BROADCASTER_KEYS;
    await mountCard(QuickActionsPanel, {});

    expect(lines()).toHaveLength(0);
    expect(document.querySelector('[data-quick-row="ad"]')).not.toBeNull();
    expect(document.querySelector('[data-quick-row="poll"]')).not.toBeNull();
  });

  it('PollDialog shows the line instead of the empty form for a moderator', async () => {
    access.held = MODERATOR_KEYS;
    await mountCard(PollDialog, { poll: null, open: true });

    expect(lines()).toHaveLength(1);
    expect(lines()[0]?.textContent?.trim()).toBe(LINE);
    expect(document.querySelectorAll('[role="dialog"] input')).toHaveLength(0);
  });

  it('PollDialog keeps its form for the broadcaster', async () => {
    access.held = BROADCASTER_KEYS;
    await mountCard(PollDialog, { poll: null, open: true });

    expect(lines()).toHaveLength(0);
    expect(document.querySelectorAll('[role="dialog"] input').length).toBeGreaterThanOrEqual(4);
  });

  it('PredictionDialog shows the line instead of the empty form for a moderator', async () => {
    access.held = MODERATOR_KEYS;
    await mountCard(PredictionDialog, { prediction: null, open: true });

    expect(lines()).toHaveLength(1);
    expect(lines()[0]?.textContent?.trim()).toBe(LINE);
    expect(document.querySelectorAll('[role="dialog"] input')).toHaveLength(0);
  });

  it('PredictionDialog keeps its form for the broadcaster', async () => {
    access.held = BROADCASTER_KEYS;
    await mountCard(PredictionDialog, { prediction: null, open: true });

    expect(lines()).toHaveLength(0);
    expect(document.querySelectorAll('[role="dialog"] input').length).toBeGreaterThanOrEqual(3);
  });
});
