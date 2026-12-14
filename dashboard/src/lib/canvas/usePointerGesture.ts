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

// One pointer gesture on a scaled canvas: a press, the travel in canvas pixels, a release. The pressed element
// takes the pointer for the whole gesture, so a frame the cursor crosses never swallows the move or the release.
// A press that barely travels stays a click. What the gesture drags is the caller's state.
import { computed, shallowRef, type Ref } from 'vue';

// A press that travels less than this many screen pixels is a click, not a drag.
const CLICK_PIXELS: number = 3;

export type GestureStep = {
  dx: number;
  dy: number;
  // Shift held: a corner frees its aspect ratio.
  shift: boolean;
};

type Running<T> = {
  state: T;
  startX: number;
  startY: number;
  moved: boolean;
};

export type GestureHandlers<T> = {
  move: (state: T, step: GestureStep) => void;
  end: (state: T, moved: boolean) => void;
};

export function usePointerGesture<T>(scale: Ref<number>, handlers: GestureHandlers<T>) {
  const current = shallowRef<Running<T> | null>(null);

  // A press is a gesture, never the start of a text selection.
  function start(event: PointerEvent, state: T): void {
    event.preventDefault();
    (event.currentTarget as Element | null)?.setPointerCapture?.(event.pointerId);

    current.value = {
      state,
      startX: event.clientX,
      startY: event.clientY,
      moved: false,
    };
  }

  /** False when no gesture runs: the move is a hover. */
  function move(event: PointerEvent): boolean {
    const running = current.value;

    if (running === null)
      return false;

    const travel = Math.hypot(event.clientX - running.startX, event.clientY - running.startY);

    if (!running.moved && travel < CLICK_PIXELS)
      return true;

    running.moved = true;

    handlers.move(running.state, {
      dx: (event.clientX - running.startX) / scale.value,
      dy: (event.clientY - running.startY) / scale.value,
      shift: event.shiftKey,
    });

    return true;
  }

  function end(): void {
    const running = current.value;

    current.value = null;

    if (running !== null) {
      handlers.end(running.state, running.moved);
    }
  }

  return {
    running: computed<boolean>(() => current.value !== null),
    start,
    move,
    end,
  };
}
