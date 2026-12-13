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

// Keeps a canvas widget alive: the preview frame gets every event the widget listens to once when it starts, then
// one event every few seconds, round and round. The samples go into the frame only, never to the bot or OBS.
import { useIntervalFn } from '@vueuse/core';
import { watch } from 'vue';

import type { WidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';
import type { JsonValue } from '@/lib/json';

/** The pause between two looped events. */
export const LOOP_MS: number = 3_000;
// The pause between the start burst's events, so an alert queue sees them one by one.
const BURST_MS: number = 400;

export function useSampleLoop(preview: WidgetPreview, sampleOf: (type: string) => JsonValue): void {
  let next = 0;

  function fireAt(index: number): void {
    const events = preview.events.value;
    const type = events[index % events.length];

    if (type !== undefined) {
      preview.fire(type, sampleOf(type));
    }
  }

  // The start burst still to fire, by event index.
  let burst: number[] = [];

  // The running widget reports what it listens to; every report starts a fresh burst.
  watch(preview.events, (events: readonly string[]) => {
    next = 0;
    burst = events.map((_, index) => index);
  });

  useIntervalFn(() => {
    const index = burst.shift();

    if (index !== undefined) {
      fireAt(index);
    }
  }, BURST_MS);

  useIntervalFn(() => {
    fireAt(next);
    next += 1;
  }, LOOP_MS);
}
