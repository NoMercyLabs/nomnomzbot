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

import type { EditorFiles } from '@/composables/useEditorBridge';
import { merge } from '@/lib/array';

// Events a widget subscribes to, read from its own source: NomNomz.on('follow'), NomNomz.on("cheer"), and the
// optional-chained NomNomz?.on?.('follow') (server preview.js SUBSCRIPTION_PATTERN).
const SUBSCRIPTION_PATTERN = /\.on\??\.?\(\s*['"]([\w.:-]+)['"]/g;

const NON_WIDGET_EVENTS: ReadonlySet<string> = new Set(['message', 'error']);

// The SDK's word for onAny, and the sample for an event without its own; neither is an event.
const EVERY_EVENT = '*';
const FALLBACK_SAMPLE = '_default';

/**
 * The events a test can send the running widget: exactly what it registered, the way the live overlay reports it to
 * the bot. A widget that listens to every event can be sent every known one.
 */
export function fireableEvents(reported: readonly string[], known: readonly string[]): string[] {
  const listened = reported.includes(EVERY_EVENT)
    ? merge(reported, known)
    : reported;
  const events = new Set(listened);

  events.delete(EVERY_EVENT);
  events.delete(FALLBACK_SAMPLE);

  return [...events];
}

/**
 * The best guess before the widget has run: the saved subscriptions plus every `.on('...')` in the code. The running
 * widget reports the real list (`fireableEvents`).
 */
export function subscribedEvents(files: EditorFiles, declared: readonly string[]): string[] {
  const events = new Set(declared);

  for (const source of Object.values(files)) {
    for (const match of source.matchAll(SUBSCRIPTION_PATTERN)) {
      const type = match[1];

      if (type && !NON_WIDGET_EVENTS.has(type)) {
        events.add(type);
      }
    }
  }

  return [...events];
}
