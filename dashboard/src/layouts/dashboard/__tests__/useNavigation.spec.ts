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

import { VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, ref, type MaybeRefOrGetter } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { queryClient } from '@/api/queryClient';

import type { NavEntry } from '../navigation';
import { filterNavByHeldKeys, useNavigation, type Navigation } from '../useNavigation';

// What the bot says the person may read; null means it has not answered yet.
const held = vi.hoisted(() => ({
  keys: null as string[] | null,
  platform: null as string[] | null,
  saas: true,
  flags: [] as string[],
  flagChannel: undefined as (() => string | null) | undefined,
}));

vi.mock('@/api/clientFlags', async () => {
  const { toValue } = await import('vue');

  return {
    useClientFlags: (channelId: MaybeRefOrGetter<string | null>) => {
      held.flagChannel = () => toValue(channelId);

      return {
        known: computed(() => true),
        on: (key: string) => held.flags.includes(key),
      };
    },
  };
});

// What the bot says about the deployment it runs as.
vi.mock('@/api/system', async () => {
  const { queryOptions } = await import('@tanstack/vue-query');

  return {
    systemStatusQuery: queryOptions({
      queryKey: ['system', 'status'],
      queryFn: async () => ({ isSaas: held.saas }),
    }),
  };
});

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({
    known: computed(() => held.platform !== null),
    can: (key: string) => held.platform?.includes(key) === true,
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({ login: 'mychannel' }),
  }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => held.keys !== null),
    held: computed(() => new Set<string>(held.keys ?? [])),
    can: (key: string) => held.keys?.includes(key) === true,
  }),
}));

const page = defineComponent({ render: () => h('div') });

function makeRouter(names: string[]): Router {
  return createRouter({
    history: createMemoryHistory(),
    routes: names.map((name) => ({
      name,
      path: `/${name}`,
      component: page,
    })),
  });
}

// Mounts a host that exposes the navigation the sidebar would read.
async function open(router: Router, path: string): Promise<Navigation> {
  await router.push(path);
  let navigation: Navigation | undefined;
  const host = defineComponent({
    setup() {
      navigation = useNavigation();

      return () => h('div');
    },
  });

  queryClient.clear();
  mount(host, { global: { plugins: [router, [VueQueryPlugin, { queryClient }]] } });
  await flushPromises();

  return navigation as Navigation;
}

const built: string[] = [
  'dashboard-home',
  'dashboard-chat',
  'dashboard-stream',
  'dashboard-commands',
  'dashboard-triggers-timers',
];

// The open state is shared by every sidebar; a storage event makes it read the cleared storage again.
beforeEach(() => {
  held.keys = null;
  held.platform = null;
  held.saas = true;
  held.flags = [];
  localStorage.clear();

  window.dispatchEvent(
    new StorageEvent('storage', { key: 'nnz.nav.groups', storageArea: localStorage }),
  );
});

afterEach(() => localStorage.clear());

describe('filterNavByHeldKeys', () => {
  const groups = [
    { key: 'a', entries: [{ id: 'one', reads: 'x:read' }, { id: 'two', reads: 'y:read' }, { id: 'three' }] },
    { key: 'b', entries: [{ id: 'four', reads: 'z:read' }] },
  ];

  it('keeps an item whose reads key is held', () => {
    const shown = filterNavByHeldKeys(groups, new Set(['x:read']));

    expect(shown[0]?.entries.map((entry) => entry.id)).toContain('one');
  });

  it('hides an item whose reads key is not held', () => {
    const shown = filterNavByHeldKeys(groups, new Set(['x:read']));

    expect(shown[0]?.entries.map((entry) => entry.id)).not.toContain('two');
  });

  it('keeps an item that names no reads key, even with no key held', () => {
    const shown = filterNavByHeldKeys(groups, new Set<string>());

    expect(shown[0]?.entries.map((entry) => entry.id)).toEqual(['three']);
  });

  it('drops a group left with no item', () => {
    const shown = filterNavByHeldKeys(groups, new Set<string>());

    expect(shown.map((group) => group.key)).toEqual(['a']);
  });
});

describe('the dashboard navigation', () => {
  it('links every entry to its page under the current channel prefix', async () => {
    const navigation = await open(makeRouter(built), '/dashboard-home');
    const stream = navigation.entries.value.find((entry) => entry.route === 'dashboard-stream');

    expect(navigation.linkTo(stream as NavEntry)).toEqual({
      name: 'u:dashboard-stream',
      params: { channelName: 'mychannel' },
    });
  });

  it('marks the page current on its channel twin route', async () => {
    const router = makeRouter(built.flatMap((name) => [name, `u:${name}`]));
    const navigation = await open(router, '/u:dashboard-stream');
    const stream = navigation.entries.value.find((entry) => entry.route === 'dashboard-stream');

    expect(navigation.isCurrent(stream as NavEntry)).toBe(true);
  });

  it('shows every page until the bot has answered, then only the pages the person may read', async () => {
    const router = makeRouter(built);

    const unknown = await open(router, '/dashboard-home');

    expect(unknown.entries.value.map((entry) => entry.label)).toEqual([
      'home',
      'chat',
      'stream',
      'commands',
      'triggersTimers',
    ]);

    held.keys = ['dashboard:read', 'chat:read'];
    const moderator = await open(router, '/dashboard-home');

    expect(moderator.entries.value.map((entry) => entry.label)).toEqual(['home', 'chat']);
    expect(moderator.groups.value.map((group) => group.key)).toEqual(['home', 'live']);
  });

  it('hides the visual editor entry while its flag is off, and shows it once the flag is on', async () => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        {
          name: 'dashboard-home',
          path: '/dashboard-home',
          component: page,
        },
        {
          name: 'dashboard-overlays',
          path: '/dashboard-overlays',
          component: page,
        },
        {
          name: 'dashboard-visual-editor',
          path: '/dashboard-visual-editor',
          component: page,
          meta: { flag: 'visual-editor' },
        },
      ],
    });

    const off = await open(router, '/dashboard-home');

    expect(off.entries.value.map((entry) => entry.route)).toEqual(['dashboard-home', 'dashboard-overlays']);

    held.flags = ['visual-editor'];
    const on = await open(router, '/dashboard-home');

    expect(on.entries.value.map((entry) => entry.route)).toEqual([
      'dashboard-home',
      'dashboard-overlays',
      'dashboard-visual-editor',
    ]);
  });

  // The bot refuses the flags read (403) to a person without feature:read, again on every window focus.
  it('asks for the channel flags only for a person who may read them', async () => {
    const router = makeRouter(['dashboard-home']);

    held.keys = ['dashboard:read'];
    await open(router, '/dashboard-home');

    expect(held.flagChannel?.()).toBeNull();

    held.keys = ['dashboard:read', 'feature:read'];
    await open(router, '/dashboard-home');

    expect(held.flagChannel?.()).toBe('c1');
  });

  it('shows a moderation page in the Moderation group, and the settings door only to one who may read a settings page', async () => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        {
          name: 'dashboard-home',
          path: '/dashboard-home',
          component: page,
        },
        {
          name: 'dashboard-settings',
          path: '/dashboard-settings',
          component: page,
          meta: { navMode: 'settings', open: true },
        },
        {
          name: 'dashboard-settings-automod',
          path: '/dashboard-settings-automod',
          component: page,
          meta: { action: 'moderation:automod:read' },
        },
        {
          name: 'dashboard-settings-billing',
          path: '/dashboard-settings-billing',
          component: page,
          meta: { navMode: 'settings', action: 'billing:read' },
        },
      ],
    });

    held.keys = ['dashboard:read', 'moderation:automod:read'];
    const moderator = await open(router, '/dashboard-home');

    expect(moderator.groups.value.find((group) => group.key === 'moderation')?.entries.map((entry) => entry.route))
      .toEqual(['dashboard-settings-automod']);

    expect(moderator.entries.value.map((entry) => entry.route)).not.toContain('dashboard-settings');

    held.keys = ['dashboard:read', 'billing:read'];
    const owner = await open(router, '/dashboard-home');

    expect(owner.entries.value.map((entry) => entry.route)).toContain('dashboard-settings');
  });

  it('hides an entry whose route read key is not held, and shows it once the key is held', async () => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        {
          name: 'dashboard-home',
          path: '/dashboard-home',
          component: page,
        },
        {
          name: 'dashboard-settings-automod',
          path: '/dashboard-settings-automod',
          component: page,
          meta: { action: 'moderation:automod:read' },
        },
      ],
    });

    held.keys = ['dashboard:read'];
    const without = await open(router, '/dashboard-home');

    expect(without.groups.value.map((group) => group.key)).not.toContain('moderation');

    held.keys = ['dashboard:read', 'moderation:automod:read'];
    const withKey = await open(router, '/dashboard-home');

    expect(withKey.groups.value.find((group) => group.key === 'moderation')?.entries.map((entry) => entry.reads))
      .toEqual(['moderation:automod:read']);
  });

  it('hides an admin entry whose platform key the person does not hold', async () => {
    const adminPages = ['dashboard-admin-tenants', 'dashboard-admin-billing', 'dashboard-admin-audit-log'];
    const router = createRouter({
      history: createMemoryHistory(),
      routes: adminPages.map((name) => ({
        name,
        path: `/${name}`,
        component: page,
        meta: { navMode: 'admin' },
      })),
    });

    held.platform = ['tenant:read', 'billing:read'];
    const navigation = await open(router, '/dashboard-admin-tenants');

    expect(navigation.entries.value.map((entry) => entry.route)).toEqual([
      'dashboard-admin-tenants',
      'dashboard-admin-billing',
    ]);

    held.platform = null;
    const unknown = await open(router, '/dashboard-admin-tenants');

    const shown = unknown.entries.value.map((entry) => entry.route);

    expect([...shown].sort()).toEqual([...adminPages].sort());
  });

  it('hides the Billing entry on a self-hosted instance, and keeps the other admin entries', async () => {
    const adminPages = ['dashboard-admin-tenants', 'dashboard-admin-billing'];
    const router = createRouter({
      history: createMemoryHistory(),
      routes: adminPages.map((name) => ({
        name,
        path: `/${name}`,
        component: page,
        meta: { navMode: 'admin' },
      })),
    });

    held.platform = ['tenant:read', 'billing:read'];
    held.saas = false;
    const selfHosted = await open(router, '/dashboard-admin-tenants');

    expect(selfHosted.entries.value.map((entry) => entry.route)).toEqual(['dashboard-admin-tenants']);

    held.saas = true;
    const hosted = await open(router, '/dashboard-admin-tenants');

    expect(hosted.entries.value.map((entry) => entry.route)).toEqual(adminPages);
  });

  it('hides the settings Billing entry on a self-hosted instance, and keeps the other settings entries', async () => {
    const settingsPages = ['dashboard-settings-resource-limits', 'dashboard-settings-billing'];
    const router = createRouter({
      history: createMemoryHistory(),
      routes: settingsPages.map((name) => ({
        name,
        path: `/${name}`,
        component: page,
        meta: { navMode: 'settings', action: 'billing:read' },
      })),
    });

    held.saas = false;
    const selfHosted = await open(router, '/dashboard-settings-resource-limits');

    expect(selfHosted.entries.value.map((entry) => entry.route)).toEqual(['dashboard-settings-resource-limits']);

    held.saas = true;
    const hosted = await open(router, '/dashboard-settings-resource-limits');

    // The sidebar lists entries by label: Billing before Resource limits.
    expect(hosted.entries.value.map((entry) => entry.route)).toEqual([...settingsPages].reverse());
  });

  it('hides an entry whose page has no route and drops a group left empty', async () => {
    const navigation = await open(makeRouter(built), '/dashboard-home');

    const labels = navigation.entries.value.map((entry) => entry.label);

    expect(labels).toEqual(['home', 'chat', 'stream', 'commands', 'triggersTimers']);
    expect(navigation.groups.value.map((group) => group.key)).toEqual(['home', 'live', 'build']);
  });

  it('shows every group open on a first visit, so a person sees every page they can go to', async () => {
    const navigation = await open(makeRouter(built), '/dashboard-chat');

    const live = navigation.groups.value.find((group) => group.key === 'live');
    const build = navigation.groups.value.find((group) => group.key === 'build');

    expect(live).toMatchObject({ open: true, holdsOpenPage: true });

    expect(build).toMatchObject({
      open: true,
      holdsOpenPage: false,
      foldable: true,
    });
  });

  it('ignores the folds saved under the old key, so every group opens again', async () => {
    localStorage.setItem('nnz.nav.folds', JSON.stringify({ build: false }));

    const navigation = await open(makeRouter(built), '/dashboard-chat');

    expect(navigation.groups.value.find((group) => group.key === 'build')?.open).toBe(true);
  });

  it('keeps a group the person folded folded after the frame mounts again, and opens it again on a second click', async () => {
    const router = makeRouter(built);
    const first = await open(router, '/dashboard-chat');

    first.toggle(first.groups.value.find((group) => group.key === 'build')!);
    await flushPromises();

    expect(JSON.parse(localStorage.getItem('nnz.nav.groups') ?? '{}')).toMatchObject({
      build: false,
    });

    const second = await open(router, '/dashboard-chat');

    expect(second.groups.value.find((group) => group.key === 'build')?.open).toBe(false);

    second.toggle(second.groups.value.find((group) => group.key === 'build')!);
    await flushPromises();
    const third = await open(router, '/dashboard-chat');

    expect(third.groups.value.find((group) => group.key === 'build')?.open).toBe(true);

    expect(JSON.parse(localStorage.getItem('nnz.nav.groups') ?? '{}')).toMatchObject({
      build: true,
    });
  });

  it('opens a folded group when the person goes to one of its pages', async () => {
    const router = makeRouter(built);
    const navigation = await open(router, '/dashboard-chat');

    navigation.toggle(navigation.groups.value.find((group) => group.key === 'build')!);
    await flushPromises();
    await router.push('/dashboard-commands');
    await flushPromises();
    await router.push('/dashboard-chat');
    await flushPromises();

    expect(navigation.groups.value.find((group) => group.key === 'build')?.open).toBe(true);
  });

  it('keeps a group open after moving to a page in another group, also after a reload', async () => {
    const router = makeRouter(built);
    const navigation = await open(router, '/dashboard-chat');

    await router.push('/dashboard-commands');
    await flushPromises();

    expect(navigation.groups.value.find((group) => group.key === 'live')?.open).toBe(true);
    expect(navigation.groups.value.find((group) => group.key === 'build')?.open).toBe(true);
    const reloaded = await open(router, '/dashboard-home');

    expect(
      reloaded.groups.value.filter((group) => group.foldable).map((group) => group.open),
    ).toEqual([true, true]);
  });

  it('never folds the group that holds the open page', async () => {
    const navigation = await open(makeRouter(built), '/dashboard-chat');

    navigation.toggle(navigation.groups.value.find((group) => group.key === 'live')!);
    await flushPromises();

    expect(navigation.groups.value.find((group) => group.key === 'live')?.open).toBe(true);
  });
});
