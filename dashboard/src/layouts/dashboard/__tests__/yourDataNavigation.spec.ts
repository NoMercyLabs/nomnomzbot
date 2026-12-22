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

import { flushPromises, mount } from '@vue/test-utils';
import { describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { queryPlugin } from '@/__tests__/queryPlugin';
import { settingsYourDataRoute } from '@/views/dashboard/settings/your-data/route';

import { dashboardNav } from '../navigation';
import { settingsNav } from '../settingsNavigation';
import { useNavigation, type Navigation } from '../useNavigation';

// A person with no role on the channel: the bot has answered and they hold no key.
vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: false }, can: () => false }),
}));

vi.mock('@/composables/useSaasInstance', () => ({
  useSaasInstance: () => ({ isSaas: ref(undefined), holds: () => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1'), current: ref({ login: 'someone' }) }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => true),
    held: computed(() => new Set<string>()),
    can: () => false,
  }),
}));

const YOUR_DATA = 'dashboard-settings-your-data';
const page = defineComponent({ render: () => h('div') });

describe('Your data in the own menu of a person', () => {
  it('is gone from the settings menu', () => {
    const routes = settingsNav.flatMap((group) => group.entries.map((entry) => entry.route));

    expect(routes).not.toContain(YOUR_DATA);
  });

  it('is in the dashboard menu with no key needed to read it', () => {
    const entries = dashboardNav.flatMap((group) => group.entries);
    const entry = entries.find((candidate) => candidate.route === YOUR_DATA);

    expect(entry).toBeDefined();
    expect(entry?.action).toBeUndefined();
  });

  it('is shown to a person with no role on the channel', async () => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{
        name: YOUR_DATA,
        path: '/x',
        meta: { open: true },
        component: page,
      }],
    });

    await router.push('/x');
    let navigation: Navigation | undefined;

    mount(
      defineComponent({
        setup() {
          navigation = useNavigation();

          return () => h('div');
        },
      }),
      { global: { plugins: [router, queryPlugin()] } },
    );

    await flushPromises();

    expect(navigation?.entries.value.map((entry) => entry.route)).toEqual([YOUR_DATA]);
  });

  it('keeps the old address', () => {
    expect(settingsYourDataRoute.path).toBe('settings/your-data');
    expect(settingsYourDataRoute.name).toBe(YOUR_DATA);
  });
});
