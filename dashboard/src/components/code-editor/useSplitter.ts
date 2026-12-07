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

import { useLocalStorage } from '@vueuse/core';
import { ref, toValue } from 'vue';

export type SplitterOptions = {
  // The localStorage key, one per panel, so the next open of the editor keeps the width.
  key: string;
  initial: number;
  min: number;
  // A function when the limit follows the window.
  max: number | (() => number);
  // The side of the editor the panel sits on: a left panel grows to the right, a right panel to the left, a bottom
  // panel upward (its size is then a height).
  side: 'left' | 'right' | 'bottom';
};

// The arrow keys move the handle this many pixels; Shift moves it by the larger step.
const KEY_STEP = 16;
const KEY_STEP_LARGE = 64;

function clamp(value: number, min: number, max: number): number {
  return Math.min(Math.max(value, min), max);
}

/**
 * The width of a side panel the viewer drags, kept in localStorage. The handle takes the pointer for the whole
 * drag, so a preview frame the cursor crosses never swallows the move or the release (server editor.js dragSplitter).
 */
export function useSplitter(options: SplitterOptions) {
  const width = useLocalStorage<number>(options.key, options.initial);
  const dragging = ref<boolean>(false);
  const direction = options.side === 'left'
    ? 1
    : -1;
  const vertical = options.side === 'bottom';
  const orientation = vertical
    ? 'horizontal'
    : 'vertical';
  const grow = vertical
    ? 'ArrowUp'
    : 'ArrowRight';
  const shrink = vertical
    ? 'ArrowDown'
    : 'ArrowLeft';
  let startAt = 0;
  let startWidth = 0;

  function max(): number {
    return Math.max(options.min, toValue(options.max));
  }

  function pointerAt(event: PointerEvent): number {
    return vertical
      ? event.clientY
      : event.clientX;
  }

  function set(next: number): void {
    width.value = clamp(Math.round(next), options.min, max());
  }

  function start(event: PointerEvent): void {
    if (event.button !== 0) return;

    event.preventDefault();
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    startAt = pointerAt(event);
    startWidth = clamp(width.value, options.min, max());
    dragging.value = true;
  }

  function move(event: PointerEvent): void {
    if (!dragging.value) return;

    set(startWidth + (pointerAt(event) - startAt) * direction);
  }

  function end(): void {
    dragging.value = false;
  }

  function key(event: KeyboardEvent): void {
    const step = event.shiftKey
      ? KEY_STEP_LARGE
      : KEY_STEP;

    if (event.key === shrink) {
      set(width.value - step * direction);
    } else if (event.key === grow) {
      set(width.value + step * direction);
    } else {
      return;
    }

    event.preventDefault();
  }

  return {
    width,
    dragging,
    orientation,
    min: options.min,
    max,
    start,
    move,
    end,
    key,
  } as const;
}
