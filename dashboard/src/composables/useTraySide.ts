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

import { readonly, ref } from 'vue';

// A row's action tray floats above it. At the top of a scrolling list there is no room there, and
// the list would cut the tray off, so that row's tray hangs below instead.
export function useTraySide() {
  const below = ref(false);

  function place(event: Event): void {
    const row = event.currentTarget;

    if (!(row instanceof HTMLElement)) return;

    const list = row.closest('[data-virtual-scroll]');
    const tray = row.querySelector('[data-tray]');

    if (!list || !tray) return;

    const room = row.getBoundingClientRect().top - list.getBoundingClientRect().top;

    below.value = room < tray.getBoundingClientRect().height;
  }

  return { below: readonly(below), place };
}
