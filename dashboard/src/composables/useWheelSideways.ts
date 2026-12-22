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

import { unrefElement, useEventListener, type MaybeComputedElementRef } from '@vueuse/core';

// A mouse wheel only turns up and down. Over a strip that scrolls sideways, that turn moves the strip.
// A sideways gesture, a strip that fits, and a strip already at its end are left to the browser, so the
// page is never trapped under the pointer.
export function useWheelSideways(target: MaybeComputedElementRef): void {
  useEventListener(() => unrefElement(target), 'wheel', moveSideways, { passive: false });
}

function moveSideways(wheel: WheelEvent): void {
  const strip = wheel.currentTarget;

  if (!(strip instanceof HTMLElement)) return;

  if (Math.abs(wheel.deltaY) <= Math.abs(wheel.deltaX)) return;

  const farthest = strip.scrollWidth - strip.clientWidth;
  const goingBack = wheel.deltaY < 0;

  if (farthest <= 0) return;

  if (goingBack && strip.scrollLeft <= 0) return;

  if (!goingBack && strip.scrollLeft >= farthest) return;

  wheel.preventDefault();
  strip.scrollLeft += wheel.deltaY;
}
