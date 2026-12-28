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
import { lookup } from '@/lib/array';
import { dashboardRoutes } from '@/router/dashboard';
import en from '@/i18n/locales/en.json';

import ledger from './fixtures/mockup-nav.json';
import { navByMode } from '../navModes';
import type { NavMode } from '../navigation';
import { useNavigation, type Navigation } from '../useNavigation';

// The ledger is the mockup navigation (base/shell.js NAV and 4-settings.html), extracted by script.
type Ledger = Record<NavMode, { group: string; entries: { label: string; icon: string }[] }[]>;

const mockup = ledger as Ledger;

// Mockup pages the owner merged into another page. Stoney, 2026-10-30: "users and channels are one and the same
// entiry ... tenants are people who are actually part of the system", so the Channels and Users pages are the
// one Tenants list now.
const mergedAway: ReadonlySet<string> = new Set(['Channels', 'Users']);

// Mockup pages that are not built yet: no menu entry until WP-SHR-46 and WP-OVL-39 give them a page.
const notBuiltYet: ReadonlySet<string> = new Set(['Gallery', 'Library']);

function withoutHidden(groups: Ledger[NavMode]): Ledger[NavMode] {
  return groups.map((group) => ({
    ...group,
    entries: group.entries.filter((entry) =>
      !mergedAway.has(entry.label) && !notBuiltYet.has(entry.label)),
  }));
}

// Mockup pages the owner moved to another group: WP-SHR-94 puts "Your data" in the person's own menu, the
// dashboard's Setup group, out of the settings' Account group.
const movedByOwner = [
  {
    entry: { label: 'Your data', icon: 'file-lock' },
    from: 'settings',
    to: 'dashboard',
    group: 'Setup',
  },
] as const;

function withMoves(mode: NavMode, groups: Ledger[NavMode]): Ledger[NavMode] {
  const leaving = movedByOwner
    .filter((move) => move.from === mode)
    .map<string>((move) => move.entry.label);

  return groups.map((group) => {
    const arriving = movedByOwner
      .filter((move) => move.to === mode && move.group === group.group)
      .map((move) => ({ ...move.entry }));
    const staying = group.entries.filter((entry) => !leaving.includes(entry.label));

    return { ...group, entries: staying.concat(arriving) };
  });
}

const planned: Ledger = {
  dashboard: withMoves('dashboard', withoutHidden(mockup.dashboard)),
  admin: withMoves('admin', withoutHidden(mockup.admin)),
  settings: withMoves('settings', withoutHidden(mockup.settings)),
};
// The viewer pages sit under /me/:channel with their own navigation (views/viewer/nav), not in a sidebar here.
const MODES = ['dashboard', 'admin', 'settings'] as const satisfies readonly NavMode[];

// Dashboard groups the owner asked for that the mockup ledger does not list. Moderation, 2026-11-24: "i am also
// still missing a ton of things from the dashboard as a moderator on a channel".
const beyondMockup: ReadonlySet<string> = new Set(['moderation']);

// Single pages the owner asked for that the mockup ledger does not list (all polls and predictions, 2026-10-15;
// the viewer chat, 2026-10-16; the quotes, 2026-10-18).
const pagesBeyondMockup: ReadonlySet<string> = new Set([
  'dashboard-events',
  'dashboard-pick-lists',
  'dashboard-polls',
  'dashboard-quotes',
  'dashboard-sounds',
  // Discord, 2026-10-15; moved into the settings 2026-10-20.
  'dashboard-settings-discord',
  'dashboard-settings-automod',
  'dashboard-settings-chat-filters',
  'dashboard-settings-shoutouts',
  'dashboard-settings-ad-scheduler',
  'dashboard-settings-blocked-terms',
  'dashboard-settings-banned',
  'dashboard-settings-unban-requests',
  'dashboard-settings-guest-star',
  'dashboard-settings-reports',
  'dashboard-settings-escalation',
  'dashboard-settings-spam-catches',
  'dashboard-settings-spam-defense',
  'dashboard-settings-trust-policy',
  'dashboard-viewer-chat',
  'dashboard-voice-triggers',
]);

const stub = defineComponent({ render: () => h('div') });

// The real route table, without the admin guard and the lazy page loaders, so the sidebar reads real names and meta.
// The navigation asks the bot what the person may read; these tests cover the frame, so nothing is known yet and nothing is hidden.
// The bot has not told the platform keys yet, so no admin entry is hidden.
vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: false }, can: () => false }),
}));

// The bot has not said whether this is the hosted deployment, so no billing entry is hidden.
vi.mock('@/composables/useSaasInstance', () => ({
  useSaasInstance: () => ({ isSaas: ref(undefined), holds: () => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref(null) }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: computed(() => false), can: () => false }),
}));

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
  const pages = navByMode[mode].filter((group) => group.key !== 'back');
  const first = pages.flatMap((group) => group.entries).find((e) => router.hasRoute(e.route));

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

function words(path: string): string {
  return path.split('.').reduce<unknown>((node, key) => (node as Record<string, unknown>)[key], en) as string;
}

// The mockup says "TTS" and "&"; the shipped words spell them out.
function same(shown: string, mockup: string): boolean {
  // A tenant is a person who joined (Stoney, 2026-10-30), so the per-channel usage page says channel.
  const aliases = {
    tts: 'text to speech',
    'tenant usage': 'channel usage',
    'access (iam)': 'access',
  } as const satisfies Record<string, string>;
  const norm = (text: string): string => text.toLowerCase().replace(/&/g, 'and');

  return norm(shown) === (lookup(aliases, norm(mockup)) ?? norm(mockup));
}

beforeEach(() => {
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: 'nnz.nav.groups', storageArea: localStorage }));
});

afterEach(() => localStorage.clear());

describe('every planned page is reachable from its sidebar', () => {
  it('plans 61 built sidebar pages in the ledger', () => {
    const total = MODES.reduce(
      (sum, mode) => sum + planned[mode].reduce((n, group) => n + group.entries.length, 0),
      0,
    );

    expect(total).toBe(61);
  });

  for (const mode of MODES) {
    describe(`the ${mode} sidebar`, () => {
      it('offers no entry that opens a "Coming soon" page', async () => {
        const router = realRouter();
        const navigation = await openMode(router, mode);
        const planned = navigation.entries.value
          .filter((entry) => router.resolve({ name: entry.route }).meta.comingSoon !== undefined)
          .map((entry) => entry.route);

        expect(planned).toEqual([]);
      });

      it('has a route in the right mode for every planned entry, in the mockup order', async () => {
        const router = realRouter();
        const navigation = await openMode(router, mode);
        // The owner moved People and Music and voice up the sidebar (2026-10-22), so each group is matched to
        // its mockup group by title and the entries inside a group keep the mockup order.
        const ledgerPlace = (key: string): number =>
          planned[mode].findIndex((group) => same(words(`frame.group.${key}`), group.group));
        const shown = navigation.groups.value
          .filter((group) => group.key !== 'back' && !beyondMockup.has(group.key))
          .map((group) => ({
            ...group,
            entries: group.entries.filter((entry) => !pagesBeyondMockup.has(entry.route)),
          }))
          .sort((a, b) => ledgerPlace(a.key) - ledgerPlace(b.key));

        // Group by group: the same number of groups, the same titles, the same entry count.
        expect(shown.map((group) => group.entries.length)).toEqual(
          planned[mode].map((group) => group.entries.length),
        );

        const titles = shown.map((group) => words(`frame.group.${group.key}`));
        const wanted = planned[mode].filter((group) => group.group !== '');

        expect(wanted.map((group) => same(titles[planned[mode].indexOf(group)] ?? '', group.group))).toEqual(
          wanted.map(() => true),
        );

        // Entry by entry: the label sits in its mockup group, an icon, and the sidebar the page opens in. The
        // entries of a group show in label order (owner 2026-12-15), so the mockup order no longer applies inside it.
        const entries = shown.flatMap((group) => group.entries);
        const inMockupGroup = shown.flatMap((group, at) =>
          group.entries.map((entry) =>
            planned[mode][at]?.entries.some((expected) =>
              same(words(`frame.nav.${entry.label}`), expected.label)) === true));

        expect(inMockupGroup).toEqual(entries.map(() => true));

        expect(entries.map((entry) => entry.icon !== undefined)).toEqual(entries.map(() => true));

        // The dashboard's Settings entry is the door to the settings sidebar.
        const landsIn = entries.map((entry) => router.resolve({ name: entry.route }).meta.navMode ?? 'dashboard');
        const door = (entry: { route: string }): NavMode =>
          entry.route === 'dashboard-settings' && mode === 'dashboard'
            ? 'settings'
            : mode;

        expect(landsIn).toEqual(entries.map(door));
      });
    });
  }
});

describe('the moderation group', () => {
  it('shows every moderation page in the main sidebar, and each page keeps that sidebar open', async () => {
    const router = realRouter();
    const navigation = await openMode(router, 'dashboard');
    const group = navigation.groups.value.find((item) => item.key === 'moderation');
    const settingsRoutes = navByMode.settings
      .flatMap((item) => item.entries)
      .map((entry) => entry.route);

    // In label order: AutoMod filters, Banned people, Blocked terms, Chat filters, Escalation, Spam catches,
    // Spam defense, Unban requests, Viewer reports.
    expect(group?.entries.map((entry) => entry.route)).toEqual([
      'dashboard-settings-automod',
      'dashboard-settings-banned',
      'dashboard-settings-blocked-terms',
      'dashboard-settings-chat-filters',
      'dashboard-settings-escalation',
      'dashboard-settings-spam-catches',
      'dashboard-settings-spam-defense',
      'dashboard-settings-unban-requests',
      'dashboard-settings-reports',
    ]);

    expect(group?.entries.map((entry) => router.resolve({ name: entry.route }).meta.navMode ?? 'dashboard'))
      .toEqual(group?.entries.map(() => 'dashboard'));

    expect(group?.entries.filter((entry) => settingsRoutes.includes(entry.route))).toEqual([]);
  });
});
