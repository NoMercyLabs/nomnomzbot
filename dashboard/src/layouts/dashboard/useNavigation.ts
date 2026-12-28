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

import { useStorage } from '@vueuse/core';
import { computed, watch, type ComputedRef } from 'vue';
import { useRoute, useRouter, type RouteLocationRaw } from 'vue-router';

import { useChannelAccess } from '@/api/access';
import { useClientFlags } from '@/api/clientFlags';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useSaasInstance } from '@/composables/useSaasInstance';
import { i18n } from '@/i18n';
import { byText } from '@/lib/order';
import { isChannelPage, pageLocation, pageName, routeChannel } from '@/router/channelRoutes';
import { isPlannedPage } from '@/router/plannedPages';
import { adminPageKey } from '@/views/dashboard/admin/adminKeys';

import { navByMode } from './navModes';
import { landingOrder, type NavEntry, type NavGroup, type NavMode } from './navigation';

// An item that names the action key its page needs to be read; an item without one is always kept.
export type ReadsGated = { reads?: string };

// A sidebar entry with the read key its page needs, when it has one.
export type GatedNavEntry = NavEntry & ReadsGated;

export type GatedNavGroup = {
  key: string;
  entries: GatedNavEntry[];
};

export type VisibleGroup = {
  key: string;
  entries: GatedNavEntry[];
  // A group of one page has nothing to fold.
  foldable: boolean;
  open: boolean;
  holdsOpenPage: boolean;
};

// Drops the items whose reads key is not held, then the groups left with no item. Pure: the held keys come from
// heldActionKeys in the access module.
export function filterNavByHeldKeys<E extends ReadsGated, G extends { entries: readonly E[] }>(
  groups: readonly G[],
  held: ReadonlySet<string>,
): Array<G & { entries: E[] }> {
  return groups
    .map((group) => ({
      ...group,
      entries: group.entries.filter((entry) => entry.reads === undefined || held.has(entry.reads)),
    }))
    .filter((group) => group.entries.length > 0);
}

export type Navigation = {
  // The sidebar the open page belongs to.
  mode: ComputedRef<NavMode>;
  groups: ComputedRef<VisibleGroup[]>;
  // The given groups with only the built pages this person may open.
  reachable: (listed: readonly NavGroup[]) => GatedNavGroup[];
  entries: ComputedRef<NavEntry[]>;
  isCurrent: (entry: NavEntry) => boolean;
  // Where the entry's link goes: the page under the channel prefix.
  linkTo: (entry: NavEntry) => RouteLocationRaw;
  toggle: (group: VisibleGroup) => void;
};

// The words an entry shows, in the active language.
function labelOf(entry: NavEntry): string {
  return i18n.global.t(`frame.nav.${entry.label}`);
}

// The word on a tab of the phone bar or the rail. A name wider than 68 px, a fifth of a 360 px phone, has a short
// word there; every list shows the full name.
export function tabLabelOf(entry: NavEntry): string {
  const short = `frame.nav.short.${entry.label}`;

  return i18n.global.te(short)
    ? i18n.global.t(short)
    : labelOf(entry);
}

function standsFirst(entry: NavEntry): boolean {
  return entry.back === true || entry.first === true;
}

// The entries of a group in the order a person reads them: a way back or the start page stays first, the rest
// follow in label order of the active language, so Dutch sorts in Dutch (owner 2026-12-15).
export function inLabelOrder<E extends NavEntry>(entries: readonly E[]): E[] {
  const byLabel = byText(labelOf);

  return [...entries].sort((left, right) =>
    Number(standsFirst(right)) - Number(standsFirst(left)) || byLabel(left, right));
}

// Which groups are open: group key to true (open) or false (folded). It outlives a reload. Every group starts open,
// so a person sees every page they can go to; only the person folds a group. The old 'nnz.nav.folds' key started
// folded and hid the menus, so it is not read.
const folds = useStorage<Record<string, boolean>>(
  'nnz.nav.groups',
  {},
);

export function useNavigation() {
  const router = useRouter();
  const route = useRoute();
  const { channelId, current } = useCurrentChannel();
  const access = useChannelAccess(channelId);
  const platform = usePlatformCan();
  const instance = useSaasInstance();
  // The bot refuses the flags to a person without feature:read, so they are not asked for: every flag stays off.
  const flagChannel = computed(() =>
    access.can('feature:read')
      ? channelId.value
      : null);
  const flags = useClientFlags(flagChannel);

  // A page behind a client flag has no entry while the flag is off, and none before the bot has answered.
  function flagOn(entry: NavEntry): boolean {
    const flag = router.resolve({ name: entry.route }).meta.flag;

    return flag === undefined || flags.on(flag);
  }

  // An admin page the person holds no platform key for has no entry either.
  function holdsAdminKey(entry: NavEntry): boolean {
    const key = adminPageKey(entry.route);

    return key === undefined || !platform.known.value || platform.can(key);
  }

  // A page the person may not read has no entry. Until the bot has answered, nothing is hidden.
  function readable(entry: NavEntry): boolean {
    if (entry.back === true)
      return true;

    if (!instance.holds(entry.route))
      return false;

    if (!holdsAdminKey(entry) || !flagOn(entry))
      return false;

    if (!access.known.value)
      return true;

    if (entry.unless !== undefined && access.can(entry.unless))
      return false;

    if (entry.opens !== undefined)
      return navByMode[entry.opens].some((group) => group.entries.some(gatedReadable));

    // The read key is not checked here: the groups hold it back through filterNavByHeldKeys.
    return true;
  }

  // The action key the page's route guard asks for: the entry's own action, else the one its route names.
  // An entry that leaves its sidebar or opens another has none.
  function readKey(entry: NavEntry): string | undefined {
    if (entry.back === true || entry.opens !== undefined)
      return undefined;

    return entry.action ?? router.resolve({ name: entry.route }).meta.action;
  }

  // A built page behind a key the person holds; an open page alone is no reason to open its sidebar.
  function gatedReadable(entry: NavEntry): boolean {
    if (entry.back === true || !router.hasRoute(entry.route) || !flagOn(entry))
      return false;

    const needed = readKey(entry);

    return needed !== undefined && access.can(needed);
  }

  // A page that is not built yet has no route or only the "Coming soon" one: no entry until it lands.
  function isBuilt(entry: NavEntry): boolean {
    return router.hasRoute(entry.route) && !isPlannedPage(router, { name: entry.route });
  }

  function isCurrent(entry: NavEntry): boolean {
    if (typeof route.name !== 'string')
      return false;

    const page = pageName(route.name);

    return page === entry.route || (entry.exact !== true && page.startsWith(`${entry.route}-`));
  }

  // Whether the person holds the read key of the page; a page with no key, or before the bot has answered, passes.
  function heldRead(entry: NavEntry): boolean {
    const needed = readKey(entry);

    return !access.known.value || needed === undefined || access.can(needed);
  }

  // The page the way back leads to: the first one of the landing order this person may open.
  function landingRoute(home: string): string {
    const open = landingOrder().find(
      (page) => isBuilt(page) && readable(page) && heldRead(page),
    );

    return open?.route ?? home;
  }

  // The channel in the address while the person is on a channel route, else the one being managed.
  function linkTo(entry: NavEntry) {
    const target = entry.back === true
      ? landingRoute(entry.route)
      : entry.route;

    if (!isChannelPage(router.resolve({ name: target }).meta))
      return { name: target } as const satisfies RouteLocationRaw;

    return pageLocation(target, routeChannel(route) ?? current.value?.login ?? null);
  }

  // The open page says which sidebar it belongs to; a page that says nothing sits in the dashboard.
  const mode = computed<NavMode>(() => route.meta.navMode ?? 'dashboard');

  function withReads(entry: NavEntry) {
    const reads = readKey(entry);

    if (reads === undefined)
      return entry;

    return { ...entry, reads } as const satisfies GatedNavEntry;
  }

  // The groups with only the built pages this person may open.
  function reachable(listed: readonly NavGroup[]): GatedNavGroup[] {
    const built = listed.map((group) => ({
      key: group.key,
      entries: group.entries
        .filter((entry) => isBuilt(entry) && readable(entry))
        .map<GatedNavEntry>(withReads),
    }));

    // Until the bot has answered, nothing is hidden.
    return access.known.value
      ? filterNavByHeldKeys(built, access.held.value)
      : built;
  }

  const groups = computed<VisibleGroup[]>(() =>
    reachable(navByMode[mode.value])
      .map((group) => {
        const entries = inLabelOrder(group.entries);
        const holdsOpenPage = entries.some(isCurrent);

        return {
          key: group.key,
          entries,
          foldable: entries.length > 1,
          open: entries.length <= 1 || holdsOpenPage || folds.value[group.key] !== false,
          holdsOpenPage,
        } as const satisfies VisibleGroup;
      })
      .filter((group) => group.entries.length > 0));

  // Opening a page opens its group and remembers that, so moving on to another group never folds it.
  watch(
    () => groups.value.find((group) => group.foldable && group.holdsOpenPage)?.key,
    (key: string | undefined) => {
      if (key !== undefined && folds.value[key] !== true) {
        folds.value = { ...folds.value, [key]: true };
      }
    },
    { immediate: true },
  );

  function toggle(group: VisibleGroup): void {
    if (!group.foldable || group.holdsOpenPage) return;

    folds.value = { ...folds.value, [group.key]: !group.open };
  }

  return {
    mode,
    groups,
    reachable,
    entries: computed(() => groups.value.flatMap((group) => group.entries)),
    isCurrent,
    linkTo,
    toggle,
  } as const satisfies Navigation;
}
