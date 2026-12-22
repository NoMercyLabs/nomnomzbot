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

import { useEventListener } from '@vueuse/core';
import {
  inject,
  onScopeDispose,
  provide,
  ref,
  type InjectionKey,
  type Ref,
} from 'vue';
import { routerKey } from 'vue-router';

// One rule for "typed work would be lost": a frame (a list with a detail, a dialog, a settings page) provides a
// guard; an editor inside it registers what it holds. Before the frame lets the person leave (another row, Escape,
// another route, a closed tab) it asks: Save, Discard or Stay. Stay keeps everything as it was.
export type LeaveChoice = 'save' | 'discard' | 'stay';

export type UnsavedSource = {
  /** True while the editor holds typed work that the saved copy does not have. */
  dirty: () => boolean;
  /** Sends the work. True when it was saved and leaving is safe; false keeps the person where they are. */
  save: () => Promise<boolean>;
  /** Puts the saved copy back. */
  discard: () => void;
};

export type UnsavedGuard = {
  /** True while the ask is on screen. */
  asking: Readonly<Ref<boolean>>;
  /** Registers an editor; the returned function removes it. */
  register: (source: UnsavedSource) => () => void;
  isDirty: () => boolean;
  /** Resolves true when the person may leave: nothing is typed, or they saved or discarded. */
  request: () => Promise<boolean>;
  /** The answer of the ask. */
  choose: (choice: LeaveChoice) => Promise<void>;
};

export function createUnsavedGuard() {
  const sources = new Set<UnsavedSource>();
  const asking = ref<boolean>(false);
  let open: Promise<boolean> | null = null;
  let answer: ((allowed: boolean) => void) | null = null;
  // The answer clears the typed work, but the editor's own state follows a tick later. The leave that
  // the answer allows must not ask a second time, so the guard lets it through until the tick is over.
  let released = false;

  const dirtySources = (): UnsavedSource[] => [...sources].filter((source) => source.dirty());

  function release(): void {
    released = true;

    setTimeout(() => {
      released = false;
    }, 0);
  }

  async function saveAll(): Promise<boolean> {
    const results: boolean[] = [];

    for (const source of dirtySources()) {
      results.push(await source.save());
    }

    return results.every(Boolean);
  }

  function finish(allowed: boolean): void {
    asking.value = false;
    open = null;

    if (allowed) {
      release();
    }

    answer?.(allowed);
    answer = null;
  }

  return {
    asking,
    register: (source) => {
      sources.add(source);

      return () => {
        sources.delete(source);
      };
    },
    isDirty: () => !released && dirtySources().length > 0,
    request: () => {
      if (open !== null)
        return open;

      if (released || dirtySources().length === 0)
        return Promise.resolve(true);

      asking.value = true;

      open = new Promise<boolean>((resolve) => {
        answer = resolve;
      });

      return open;
    },
    choose: async (choice) => {
      if (choice === 'stay')
        return finish(false);

      if (choice === 'discard') {
        dirtySources().forEach((source) => {
          source.discard();
        });

        return finish(true);
      }

      return finish(await saveAll());
    },
  } as const satisfies UnsavedGuard;
}

const guardKey: InjectionKey<UnsavedGuard> = Symbol('unsavedGuard');

/** Makes a guard for this frame, and asks before a route change or a closed tab loses typed work. */
export function provideUnsavedGuard(): UnsavedGuard {
  const guard = createUnsavedGuard();

  provide(guardKey, guard);

  useEventListener(window, 'beforeunload', (event) => {
    if (guard.isDirty()) {
      event.preventDefault();
    }
  });

  // Every navigation (another route, another row or tab in the address) asks first. Without a router (a unit
  // test of one panel) there is no route to guard.
  const router = inject(routerKey, null);

  if (router !== null) {
    onScopeDispose(router.beforeEach(() => guard.request()));
  }

  return guard;
}

/** The nearest frame's guard, for a control that leaves (Escape, Back, Cancel); absent outside a frame. */
export function injectUnsavedGuard(): UnsavedGuard | null {
  return inject(guardKey, null);
}

/** Runs `leave` once the person may leave; Stay drops it. Outside a frame it runs at once. */
export async function leaveWhenAllowed(
  guard: UnsavedGuard | null,
  leave: () => void,
): Promise<void> {
  if (guard === null || (await guard.request())) {
    leave();
  }
}

/** An editor reports its typed work to the nearest frame, until it is gone. */
export function useUnsavedGuard(source: UnsavedSource): void {
  const unregister = injectUnsavedGuard()?.register(source);

  if (unregister !== undefined) {
    onScopeDispose(unregister);
  }
}
