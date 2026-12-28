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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter, type RouteRecordRaw, type Router } from 'vue-router';

import { queryPlugin } from '@/__tests__/queryPlugin';
import { i18n } from '@/i18n';
import { compareText } from '@/lib/order';
import { dashboardRoutes } from '@/router/dashboard';

import { navByMode } from '../navModes';
import type { NavMode } from '../navigation';
import { useNavigation, type Navigation } from '../useNavigation';

// The guard of the owner's complaint (2026-12-15): "the sidebar has sub items that are not sorted within its
// group". Whatever the sidebar renders, every group reads in label order, in every language, with a way back first.

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: false }, can: () => false }),
}));

vi.mock('@/composables/useSaasInstance', () => ({
  useSaasInstance: () => ({ isSaas: ref(undefined), holds: () => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref(null) }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: computed(() => false), can: () => false }),
}));

const MODES = ['dashboard', 'settings', 'admin'] as const satisfies readonly NavMode[];
const stub = defineComponent({ render: () => h('div') });

function realRouter(): Router {
  const children: RouteRecordRaw[] = (dashboardRoutes.children ?? []).map(
    (child) => ({
      ...child,
      beforeEnter: undefined,
      component: stub,
    }) as RouteRecordRaw,
  );

  return createRouter({
    history: createMemoryHistory(),
    routes: children.map((child) => ({ ...child, path: `/app/${child.path}` })),
  });
}

async function openMode(router: Router, mode: NavMode): Promise<Navigation> {
  const first = navByMode[mode]
    .filter((group) => group.key !== 'back')
    .flatMap((group) => group.entries)
    .find((entry) => router.hasRoute(entry.route));

  await router.push({ name: first?.route ?? 'missing' });
  let navigation: Navigation | undefined;
  const host = defineComponent({
    setup() {
      navigation = useNavigation();

      return () => h('div');
    },
  });

  mount(host, { global: { plugins: [router, queryPlugin()] } });
  await flushPromises();

  return navigation as Navigation;
}

beforeEach(() => {
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: 'nnz.nav.groups', storageArea: localStorage }));
});

afterEach(() => {
  localStorage.clear();
  i18n.global.locale.value = 'en';
});

describe('the sidebar groups read in label order', () => {
  for (const mode of MODES) {
    it(`in the ${mode} sidebar`, async () => {
      const navigation = await openMode(realRouter(), mode);
      const groups = navigation.groups.value;

      expect(groups.length).toBeGreaterThan(0);

      for (const group of groups) {
        const labels = group.entries
          .filter((entry) => entry.back !== true && entry.first !== true)
          .map((entry) => i18n.global.t(`frame.nav.${entry.label}`));
        const inOrder = labels.every((label, at) =>
          at === 0 || compareText(labels[at - 1] ?? '', label) <= 0);

        expect({
          group: group.key,
          labels,
          inOrder,
        }).toEqual({
          group: group.key,
          labels,
          inOrder: true,
        });
      }
    });
  }

  it('keeps a way back first in its group', async () => {
    const navigation = await openMode(realRouter(), 'settings');
    const back = navigation.groups.value.find((group) => group.key === 'back');

    expect(back?.entries.map((entry) => entry.back)).toEqual([true]);
  });

  it.each(['en', 'nl'] as const)('starts the admin sidebar with Overview, in %s', async (language) => {
    i18n.global.locale.value = language;
    const navigation = await openMode(realRouter(), 'admin');
    const activity = navigation.groups.value.find((group) => group.key === 'admin.activity');
    const labels = activity?.entries.map((entry) => entry.label) ?? [];

    expect(labels[0]).toBe('admin.overview');
    expect(labels.length).toBeGreaterThan(3);
  });
});
