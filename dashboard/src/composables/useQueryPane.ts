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

import { tryOnScopeDispose } from '@vueuse/core';
import { computed, type ComputedRef } from 'vue';
import { useRoute, useRouter, type LocationQuery } from 'vue-router';

import { merge } from '@/lib/array';
import { compareText } from '@/lib/order';

// A detail pane that lives in the route query (?user=) opens with one history step and closes by popping it,
// as in a native app. Stoney 2026-11-03: "i want EVERYTHING to have a history state, and a close is a history pop".
// Opening while a pane is open replaces, so switching rows in a list does not stack steps. A pane that opened
// from a pasted link has no earlier step of ours, so its close replaces the entry instead of leaving the page.
// `companions` are other keys that belong to the same pane (a tab of the open person, the other kind of
// command): opening drops them and closing removes them with the key.
export interface QueryPane {
  id: ComputedRef<string | null>;
  open: (id: string) => void;
  close: () => void;
  select: (id: string | null | undefined) => void;
}

interface MountedPane {
  key: string;
  companions: readonly string[];
}

// The panes mounted now, so a tab strip (usePageView) can tell that its key belongs to a pane that is open.
const mountedPanes: MountedPane[] = [];

export function paneOwnsKey(query: LocationQuery, tabKey: string): boolean {
  return mountedPanes.some((pane) =>
    pane.companions.includes(tabKey) && typeof query[pane.key] === 'string');
}

function omit(query: LocationQuery, keys: readonly string[]): LocationQuery {
  const kept = Object.entries(query).filter(([name]) => !keys.includes(name));

  return Object.fromEntries(kept);
}

/** The address of the page with every mounted pane closed: where a pane's back link goes in a new tab. */
export function withoutOpenPanes(query: LocationQuery): LocationQuery {
  return omit(query, mountedPanes.flatMap((pane) => [pane.key, ...pane.companions]));
}

function signature(query: LocationQuery): string {
  const entries = Object.entries(query).sort(([a], [b]) => compareText(a, b));

  return JSON.stringify(entries);
}

// `inLayer` is for a pane the page shows in a drawer or a sheet. That layer takes a history step of its own (see
// useBackCloses), so the push that opens the pane carries it and the two are one step.
export function useQueryPane(
  key: string,
  companions: readonly string[] = [],
  { inLayer = false }: { inLayer?: boolean } = {},
) {
  const route = useRoute();
  const router = useRouter();
  const names = merge([key], companions);

  const mounted: MountedPane = { key, companions };

  mountedPanes.push(mounted);

  tryOnScopeDispose(() => {
    mountedPanes.splice(mountedPanes.indexOf(mounted), 1);
  });

  const id = computed<string | null>(() => {
    const value = route.query[key];

    return typeof value === 'string'
      ? value
      : null;
  });

  function isOpen(): boolean {
    return names.some((name) => typeof route.query[name] === 'string');
  }

  function open(next: string): void {
    const query = { ...omit(route.query, companions), [key]: next };

    if (isOpen()) {
      void router.replace({ query });

      return;
    }

    void router.push(inLayer
      ? { query, state: { backLayers: 1 } }
      : { query });
  }

  // The step before this one is ours only when it is this page; it is the page without the pane, or (for a pasted
  // link shown in a layer) the pasted entry itself, under the layer step that useBackCloses added on top of it.
  function earlierQuery(): LocationQuery | null {
    const { back, backLayers } = router.options.history.state;

    if (typeof back !== 'string')
      return null;

    const earlier = router.resolve(back);

    if (earlier.path !== route.path)
      return null;

    const holdsPane = names.some((name) => name in earlier.query);
    const onLayerStep = inLayer && Number(backLayers ?? 0) > 0;

    return holdsPane && !onLayerStep
      ? null
      : earlier.query;
  }

  // A tab changed inside the pane left the earlier entry on the old tab: land on it, then take the new one in place.
  function keepAfterPop(rest: LocationQuery): void {
    const stop = router.afterEach(() => {
      stop();
      void router.replace({ query: rest });
    });
  }

  function close(): void {
    const rest = omit(route.query, names);
    const earlier = earlierQuery();

    if (earlier === null) {
      void router.replace({ query: rest });

      return;
    }

    if (signature(earlier) !== signature(rest)) {
      keepAfterPop(rest);
    }

    router.back();
  }

  // For a picker that hands back an id, or nothing when the choice is cleared.
  function select(next: string | null | undefined): void {
    if (typeof next === 'string') {
      open(next);

      return;
    }

    close();
  }

  return {
    id,
    open,
    close,
    select,
  } as const satisfies QueryPane;
}
