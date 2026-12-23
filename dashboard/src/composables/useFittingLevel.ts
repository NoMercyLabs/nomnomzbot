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

import { useResizeObserver } from '@vueuse/core';
import {
  computed,
  nextTick,
  onMounted,
  readonly,
  ref,
  watch,
  type Ref,
  type ShallowRef,
  type WatchSource,
} from 'vue';

// A row has no room when it scrolls sideways, or when its text field cuts off its own placeholder.
function overflows(row: HTMLElement): boolean {
  if (row.clientWidth === 0)
    return false;

  if (row.scrollWidth > row.clientWidth)
    return true;

  const input = row.querySelector<HTMLInputElement>('input[placeholder]');

  if (!input)
    return false;

  const context = document.createElement('canvas').getContext('2d');

  if (!context)
    return false;

  const style = getComputedStyle(input);

  context.font = `${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;

  const padding = Number.parseFloat(style.paddingLeft) + Number.parseFloat(style.paddingRight);
  const room = input.clientWidth - padding;

  return context.measureText(input.placeholder).width > room;
}

// The lowest level at which a one-line row holds its controls; each level up gives more room. It measures the
// width that is there, so a longer language needs no breakpoint of its own.
export function useFittingLevel(
  row: Readonly<ShallowRef<HTMLElement | null>>,
  highest: () => number,
  content: WatchSource,
): Readonly<Ref<number>> {
  const level = ref(0);
  let latest = 0;

  async function fit(): Promise<void> {
    latest += 1;

    const run = latest;

    level.value = 0;
    await nextTick();

    while (run === latest && level.value < highest() && row.value && overflows(row.value)) {
      level.value += 1;
      await nextTick();
    }
  }

  useResizeObserver(row, () =>
    void fit());

  watch(content, () => void fit(), { flush: 'post' });

  // A late font or style makes a control grow while the row keeps its width. At the highest level there
  // is nothing left to move, and measuring again would repeat for ever.
  const controls = computed(() =>
    level.value >= 0
      ? Array.from(row.value?.querySelectorAll<HTMLElement>(':scope > *') ?? [])
      : []);

  useResizeObserver(controls, () => {
    if (level.value < highest() && row.value && overflows(row.value)) {
      void fit();
    }
  });

  onMounted(() => {
    // The web font is wider than the fallback the first measurement may have seen.
    void document.fonts?.ready.then(fit);
  });

  return readonly(level);
}
