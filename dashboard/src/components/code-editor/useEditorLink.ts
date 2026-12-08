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

// The open code editor is part of the address (?code=open next to the open item), so Edit code is a real link: it
// opens in a new tab or window, and a reload keeps the editor open (Stoney, 2026-12-08: "Make the edit code button
// a proper link button that allows opening in a new tab or window").
// The address changes in place: the editor window adds its own back step (useBackLayer).
import { computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';

const OPEN = 'open';

export type EditorLinkOptions = {
  /** The item is loaded and this person may edit its code. */
  ready: () => boolean;
  open: () => Promise<void>;
  isOpen: () => boolean;
  close: () => Promise<void> | void;
};

export function useEditorLink(options: EditorLinkOptions) {
  const route = useRoute();
  const router = useRouter();
  const to = computed(() => ({ query: { ...route.query, code: OPEN } }));
  const wanted = computed<boolean>(() => route.query.code === OPEN && options.ready());

  async function leaveAddress(): Promise<void> {
    if (route.query.code === undefined) return;

    const { code: _code, ...query } = route.query;

    await router.replace({ query });
  }

  // A failed open takes the address back, so the next click tries again.
  async function follow(isWanted: boolean): Promise<void> {
    if (!isWanted || options.isOpen()) return;

    try {
      await options.open();
    } finally {
      if (!options.isOpen()) {
        await leaveAddress();
      }
    }
  }

  watch(wanted, follow, { immediate: true });

  async function close(): Promise<void> {
    // The close also reads the list again; the address does not wait for that.
    const closing = options.close();

    await leaveAddress();
    await closing;
  }

  return { to, close } as const;
}
