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

// A canvas shown whole in its card: the scale that fits it, and screen pixels turned into canvas pixels, so a
// mark, a handle or a snap distance keeps its screen size at any zoom.
import { computed, toValue, type MaybeRefOrGetter, type Ref } from 'vue';

import { useBoxSize } from '@/composables/useLayout';

import type { CanvasSize } from './box';

// A card with no size yet still shows the canvas, tiny.
const MIN_SCALE: number = 0.05;

export function fitScale(room: CanvasSize, canvas: CanvasSize): number {
  return Math.max(MIN_SCALE, Math.min(room.width / canvas.width, room.height / canvas.height));
}

export function useCanvasView(
  frame: Ref<HTMLElement | null>,
  canvas: MaybeRefOrGetter<CanvasSize>,
) {
  const room = useBoxSize(frame);
  const scale = computed<number>(() =>
    fitScale({ width: room.width.value, height: room.height.value }, toValue(canvas)));

  /** Screen pixels in canvas pixels. */
  function screen(pixels: number): number {
    return pixels / scale.value;
  }

  /** Screen pixels as a CSS length on the canvas. */
  function screenPx(pixels: number): string {
    return `${screen(pixels)}px`;
  }

  return {
    scale,
    screen,
    screenPx,
  };
}
