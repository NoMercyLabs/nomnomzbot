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

// Events a widget subscribes to, read from its own source: nnz.on('follow'), NomNomz.on("cheer"), and the
// optional-chained nnz?.on?.('follow') (server preview.js SUBSCRIPTION_PATTERN).
const SUBSCRIPTION_PATTERN = /\.on\??\.?\(\s*['"]([\w.:-]+)['"]/g;

const NON_WIDGET_EVENTS: ReadonlySet<string> = new Set(['message', 'error']);

/**
 * The list the live overlay routes by: the saved subscriptions plus every `.on('...')` in the code, which the
 * server adds on the next build, so a handler typed a moment ago is reachable before the save.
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
