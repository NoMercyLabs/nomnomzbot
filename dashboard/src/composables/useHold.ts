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

import { onLongPress, useEventListener } from '@vueuse/core';
import type { Ref } from 'vue';

// A finger held on an element, as a phone opens a message's menu. The click that ends the hold presses nothing,
// and the browser's own hold menu stays away. A link keeps its own hold menu, and a mouse never holds.
export function useHold(
  target: Readonly<Ref<HTMLElement | null>>,
  enabled: () => boolean,
  onHold: (press: MouseEvent) => void,
): void {
  let held = false;
  let byFinger = false;

  function applies(event: Event): boolean {
    const onLink = event.target instanceof Element && event.target.closest('a') !== null;

    return enabled() && byFinger && !onLink;
  }

  function hold(event: MouseEvent): void {
    if (held || !applies(event)) return;

    held = true;
    onHold(event);
  }

  useEventListener(target, 'pointerdown', (event: PointerEvent) => {
    held = false;
    byFinger = event.pointerType !== 'mouse';
  }, { capture: true });

  onLongPress(target, hold);

  // A phone can ask for its own menu before the hold time is over: that is the same hold.
  useEventListener(target, 'contextmenu', (event: MouseEvent) => {
    if (!applies(event)) return;

    event.preventDefault();
    hold(event);
  });

  useEventListener(target, 'click', (event: Event) => {
    if (!held) return;

    held = false;
    event.preventDefault();
    event.stopPropagation();
  }, { capture: true });
}
