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

// Loops a canvas widget's samples while its loop is on: every event the widget listens to once when the loop turns
// on, then one event every few seconds, round and round. With the loop off the widget gets nothing here and waits
// for a Test click. The samples go into the frame only, never to the bot or OBS.
import { useIntervalFn } from '@vueuse/core';
import { type MaybeRefOrGetter, toValue, watch } from 'vue';

import type { WidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';
import type { JsonValue } from '@/lib/json';

/** The pause between two looped events. */
export const LOOP_MS: number = 3_000;
// The pause between the start burst's events, so an alert queue sees them one by one.
const BURST_MS: number = 400;

export function useSampleLoop(
  preview: WidgetPreview,
  sampleOf: (type: string) => JsonValue,
  looping: MaybeRefOrGetter<boolean>,
): void {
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

  // A new event list or the loop turning on starts a fresh burst; the loop turning off drops what is left of it.
  watch([preview.events, () => toValue(looping)], ([events, on]: [readonly string[], boolean]) => {
    next = 0;

    burst = on
      ? events.map((_, index) => index)
      : [];
  });

  useIntervalFn(() => {
    const index = burst.shift();

    if (index !== undefined) {
      fireAt(index);
    }
  }, BURST_MS);

  useIntervalFn(() => {
    if (!toValue(looping)) return;

    fireAt(next);
    next += 1;
  }, LOOP_MS);
}
