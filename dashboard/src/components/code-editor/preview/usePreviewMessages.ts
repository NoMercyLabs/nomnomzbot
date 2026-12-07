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

// The preview frame's messages, from that frame only (server preview.js window 'message' listener), and the
// messages down to it. The frame is sandboxed without allow-same-origin, so its origin is opaque and every
// message down goes to '*'; only the source check tells its messages apart.
import { useEventListener } from '@vueuse/core';
import type { ShallowRef } from 'vue';
import type { JsonValue } from '@/lib/json';
import { decodeFrameMessage, type ConsoleMessage, type ErrorMessage, type HostActionMessage } from './preview-sdk';
import type { LogEntry } from './preview-log';

export type FrameHandlers = {
  console: (entry: ConsoleMessage) => void;
  subscriptions: (events: readonly string[]) => void;
  hostAction: (entry: HostActionMessage) => void;
  log: (entry: LogEntry) => void;
  error: (entry: ErrorMessage) => void;
};

export function usePreviewMessages(
  frame: Readonly<ShallowRef<HTMLIFrameElement | null>>,
  handlers: FrameHandlers,
) {
  useEventListener(window, 'message', (event: MessageEvent<JsonValue>) => {
    if (!frame.value || event.source !== frame.value.contentWindow) return;

    const entry = decodeFrameMessage(event.data);

    if (entry === null) return;

    if (entry.kind === 'console') {
      handlers.console(entry);

      return;
    }

    if (entry.kind === 'subscriptions') {
      handlers.subscriptions(entry.events);

      return;
    }

    if (entry.kind === 'previewAction') {
      handlers.hostAction(entry);

      return;
    }

    handlers.log(entry);

    if (entry.kind === 'error') {
      handlers.error(entry);
    }
  });

  // A message is JSON. The copy drops every Vue proxy inside it: a browser refuses to clone a proxy (DataCloneError),
  // and a fired sample comes from reactive state.
  function post(message: object): void {
    const plain: JsonValue = JSON.parse(JSON.stringify(message));

    frame.value?.contentWindow?.postMessage(plain, '*');
  }

  return { post } as const;
}
