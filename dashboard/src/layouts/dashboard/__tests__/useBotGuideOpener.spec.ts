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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { queryPlugin } from '@/__tests__/queryPlugin';
import { viewAs } from '@/api/viewAs';
import { postponedGuides, useBotChoice } from '@/composables/useBotChoice';

import { useBotGuideOpener } from '../useBotGuideOpener';

const channel = vi.hoisted(() => ({
  kind: 'own',
  isLive: false,
  keys: [] as string[],
  choice: null as string | null,
  acting: false,
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    isLoaded: ref(true),
    current: ref({
      kind: channel.kind,
      isLive: channel.isLive,
      suspension: null,
    }),
  }),
}));

vi.mock('@/composables/useActAs', () => ({
  useActAsExit: () => ({ acting: ref(channel.acting) }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => channel.keys.includes(key),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async () => ({
      data: {
        data: {
          choice: channel.choice,
          ownAccount: { twitchUserId: '1', login: 'streamer' },
        },
      },
      response: { ok: true, status: 200 },
    }),
  },
}));

const blank = { template: '<div />' };
let mounted: VueWrapper | null = null;

async function openHome(): Promise<Router> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: ['dashboard-home', 'dashboard-chat', 'dashboard-bot-guide'].map((name) => ({
      name,
      path: `/${name}`,
      component: blank,
    })),
  });

  await router.push('/dashboard-home');

  const Host = defineComponent({
    setup() {
      useBotGuideOpener();
      const { postpone } = useBotChoice();

      return () => h('button', { onClick: postpone });
    },
  });

  mounted = mount(Host, { global: { plugins: [router, queryPlugin()] } });
  await flushPromises();
  await flushPromises();

  return router;
}

beforeEach(() => {
  channel.kind = 'own';
  channel.isLive = false;
  channel.keys = ['channelbot:read', 'channelbot:connect'];
  channel.choice = null;
  channel.acting = false;
  postponedGuides.value = [];
  viewAs.value = '';
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  viewAs.value = '';
});

describe('the guide opens by itself', () => {
  it('for the streamer whose channel has no choice yet', async () => {
    const router = await openHome();

    expect(router.currentRoute.value.name).toBe('dashboard-bot-guide');
  });

  it.each([
    ['a moderator of the channel', () => { channel.kind = 'moderating'; }],
    ['a person without the bot key', () => { channel.keys = ['channelbot:read']; }],
    ['a live channel', () => { channel.isLive = true; }],
    ['a stored choice', () => { channel.choice = 'shared'; }],
    ['an admin who acts as the streamer', () => { channel.acting = true; }],
    ['a streamer who looks through the eyes of a viewer', () => { viewAs.value = 'viewer'; }],
  ])('never for %s', async (_, change) => {
    change();
    const router = await openHome();

    expect(router.currentRoute.value.name).toBe('dashboard-home');
  });

  it('stays away after "Later" and comes back on the next visit', async () => {
    postponedGuides.value = ['c1'];
    const sameVisit = await openHome();

    expect(sameVisit.currentRoute.value.name).toBe('dashboard-home');

    mounted?.unmount();
    // The browser drops the session storage with the tab, so the next visit starts without it.
    postponedGuides.value = [];
    const nextVisit = await openHome();

    expect(nextVisit.currentRoute.value.name).toBe('dashboard-bot-guide');
  });

  it('remembers "Later" for this visit only, never in the storage that outlives the tab', async () => {
    channel.isLive = true;
    await openHome();
    await mounted!.find('button').trigger('click');
    await flushPromises();

    expect(sessionStorage.getItem('nnz.botGuide.later')).toContain('c1');
    expect(localStorage.getItem('nnz.botGuide.later')).toBeNull();
  });

  // A dock and a popout have a layout of their own, so only the dashboard layout may mount the opener.
  it('from the dashboard layout only, so never in a dock or a popout', () => {
    const root = resolve(process.cwd(), 'src');
    const words = (path: string): string => readFileSync(resolve(root, path), 'utf8');

    expect(words('layouts/DashboardLayout.vue')).toContain('useBotGuideOpener();');
    expect(words('router/popout.ts')).not.toContain('DashboardLayout');
  });
});
