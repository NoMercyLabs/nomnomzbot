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

// The canvas widgets' preview frames by widget id, so the inspector's Test buttons fire a sample into the frame on
// the canvas. A test never leaves the editor: nothing goes to the bot, the live overlay or OBS.
import { inject, type InjectionKey, provide, shallowReactive } from 'vue';

/** Fires one event's sample into a widget's preview frame. */
export type FireSample = (type: string) => void;

export type PreviewFires = {
  /** Adds a widget's frame; the returned function takes it out again. */
  register: (widgetId: string, fire: FireSample) => () => void;
  /** Whether the widget has a frame on the canvas. */
  has: (widgetId: string) => boolean;
  /** Fires the event into the widget's frame; false when the widget has no frame. */
  fire: (widgetId: string, type: string) => boolean;
};

const previewFiresKey: InjectionKey<PreviewFires> = Symbol('previewFires');

export function createPreviewFires() {
  const frames = shallowReactive(new Map<string, FireSample>());

  return {
    register(widgetId: string, fire: FireSample): () => void {
      frames.set(widgetId, fire);

      return () => {
        if (frames.get(widgetId) === fire) {
          frames.delete(widgetId);
        }
      };
    },
    has: (widgetId: string): boolean => frames.has(widgetId),
    fire(widgetId: string, type: string): boolean {
      const fire = frames.get(widgetId);

      fire?.(type);

      return fire !== undefined;
    },
  } as const satisfies PreviewFires;
}

export function providePreviewFires(): PreviewFires {
  const fires = createPreviewFires();

  provide(previewFiresKey, fires);

  return fires;
}

/** The editor's frames; outside the editor an empty set, so a Test there fires nothing. */
export function usePreviewFires(): PreviewFires {
  return inject(previewFiresKey, createPreviewFires, true);
}
