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
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';

import ChannelPointsView from '../ChannelPointsView.vue';
import en from '../i18n/en.json';

type Query = {
  status?: string;
  Page?: number;
  PageSize?: number;
};
type Options = { params?: { path?: Record<string, unknown>; query?: Query } };

const posts: { path: string; ids?: Record<string, unknown> }[] = [];
let reward: Record<string, unknown> = {};
let timers: Record<string, unknown>[] = [];
let queue: Record<string, unknown>[] = [];

const ok = (data: unknown): { data: { data: unknown }; response: { status: number } } => ({
  data: { data },
  response: { status: 200 },
});

const redemption = (id: string, status: string) => ({
  redemptionId: id,
  rewardId: 'r1',
  rewardTitle: 'Hydrate',
  userId: 'u1',
  userDisplayName: 'Viewer',
  cost: 500,
  status,
  redeemedAt: '2026-10-15T12:00:00Z',
}) as const satisfies Record<string, unknown>;

// The server holds the newest request first and hands out one page of what the query asks for.
function page(query: Query): unknown {
  const size = query.PageSize ?? 25;
  const start = ((query.Page ?? 1) - 1) * size;
  const rows = queue.filter((row) =>
    query.status === undefined || row.status === query.status);

  return {
    data: { data: rows.slice(start, start + size), hasMore: rows.length > start + size },
    response: { status: 200 },
  };
}

function read(path: string, options?: Options): unknown {
  if (path.endsWith('/roles/effective/me'))
    return ok({ heldActionKeys: ['reward:read', 'reward:manage', 'reward:sync'] });

  if (path.endsWith('/rewards/availability'))
    return ok({ channelPointsAvailable: true, broadcasterType: 'affiliate' });

  if (path.endsWith('/rewards/redemptions'))
    return page(options?.params?.query ?? {});

  if (path.endsWith('/redemption-timers'))
    return ok(timers);

  if (path.endsWith('/rewards'))
    return ok([reward]);

  if (path.endsWith('/pipelines'))
    return { data: { data: [], hasMore: false }, response: { status: 200 } };

  return ok(null);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => read(path, options),
    POST: async (path: string, options?: Options) => {
      posts.push({ path, ids: options?.params?.path });

      return { response: { status: 200 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

async function open(address = '/'): Promise<VueWrapper> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: ChannelPointsView }],
  });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  await router.push(address);

  const framed = defineComponent(() => () => h(TooltipProvider, () =>
    h(ChannelPointsView)));

  mounted = mount(framed, {
    attachTo: document.body,
    global: {
      plugins: [i18n, router, [VueQueryPlugin, { queryClient }]],
    },
  });

  await flushPromises();

  return mounted;
}

beforeEach(() => {
  posts.length = 0;
  timers = [];
  queue = [];

  reward = {
    id: 'r1',
    title: 'Hydrate',
    cost: 500,
    isEnabled: true,
    isManageable: true,
    isOnTwitch: true,
    isPaused: false,
  };

  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('rewards and Twitch', () => {
  it('syncs with Twitch from the rewards page', async () => {
    const view = await open();

    await view.get('[data-reward-sync]').trigger('click');
    await flushPromises();

    expect(posts.map((post) =>
      post.path)).toEqual(['/api/v{version}/channels/{channelId}/rewards/sync']);
  });

  it('says how many saved rewards a click will create, and creates nothing before it', async () => {
    reward = { ...reward, isOnTwitch: false };

    const view = await open();

    expect(view.get('[data-reward-sync-waiting]').text()).toContain('1 reward is saved here');
    expect(view.get('[data-reward-sync]').text()).toBe('Create 1 on Twitch');
    expect(posts).toHaveLength(0);
  });

  it('takes control of a reward another app made', async () => {
    reward = { ...reward, isManageable: false };

    const view = await open();

    await view.get('[data-reward-row]').trigger('click');
    await flushPromises();
    (document.body.querySelector('[data-reward-take-over-button]') as HTMLButtonElement).click();
    await flushPromises();

    expect(posts[0]?.path).toContain('/rewards/{rewardId}/recreate');
    expect(posts[0]?.ids?.rewardId).toBe('r1');
  });

  it('lists a running timer and pauses it', async () => {
    timers = [
      {
        id: 't1',
        rewardTitle: 'Hydrate',
        redeemedBy: 'Viewer',
        status: 'running',
        remainingSeconds: 90,
      },
    ];

    const view = await open('/?view=redemptions');

    expect(view.get('[data-reward-timer="t1"]').text()).toContain('1:30');

    await view.get('[data-timer-pause]').trigger('click');
    await flushPromises();

    expect(posts[0]?.path).toContain('/redemption-timers/{timerId}/pause');
    expect(posts[0]?.ids?.timerId).toBe('t1');
  });

  it('still shows an old waiting request behind 100 newer finished ones', async () => {
    queue = [
      ...Array.from({ length: 100 }, (_, index) =>
        redemption(`new${index}`, 'fulfilled')),
      redemption('old', 'unfulfilled'),
    ];

    const view = await open('/?view=redemptions');

    expect(view.find('[data-redemption-item="old"]').exists()).toBe(true);
  });

  it('asks for every page of waiting requests', async () => {
    queue = Array.from({ length: 130 }, (_, index) =>
      redemption(`w${index}`, 'unfulfilled'));

    const view = await open('/?view=redemptions');

    expect(view.findAll('[data-redemption-item]')).toHaveLength(130);
  });
});
