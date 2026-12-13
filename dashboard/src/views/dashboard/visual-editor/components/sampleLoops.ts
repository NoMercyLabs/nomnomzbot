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

// Which canvas widgets loop their samples, by widget id. Every widget starts with the loop off: it shows its idle
// look and plays one sample per Test click. Stoney 2026-12-13: "the only thing that we need is loop on or loop off."
import { inject, type InjectionKey, provide, shallowReactive } from 'vue';

export type SampleLoops = {
  isOn: (widgetId: string) => boolean;
  set: (widgetId: string, on: boolean) => void;
};

export const sampleLoopsKey: InjectionKey<SampleLoops> = Symbol('sampleLoops');

export function createSampleLoops() {
  const looping = shallowReactive(new Set<string>());

  return {
    isOn: (widgetId: string): boolean => looping.has(widgetId),
    set(widgetId: string, on: boolean): void {
      if (on) {
        looping.add(widgetId);
      } else {
        looping.delete(widgetId);
      }
    },
  } as const satisfies SampleLoops;
}

export function provideSampleLoops(): SampleLoops {
  const loops = createSampleLoops();

  provide(sampleLoopsKey, loops);

  return loops;
}

/** The editor's loop switches; outside the editor every loop is off. */
export function useSampleLoops(): SampleLoops {
  return inject(sampleLoopsKey, createSampleLoops, true);
}
