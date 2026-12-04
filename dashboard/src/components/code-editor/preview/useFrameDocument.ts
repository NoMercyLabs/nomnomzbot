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

// Hands the widget document to the preview frame. The frame is the bot's /editor/preview-frame.html, not a
// srcdoc made here: that would carry the dashboard's policy, which blocks the document's inline scripts, while
// the bot's page carries the editor's policy (SecurityHeadersMiddleware) and shows the document in a srcdoc of
// its own. The page says when it is ready; from then on every new document is sent as it is built.
import { useEventListener } from '@vueuse/core';
import { watch, type Ref, type ShallowRef } from 'vue';
import type { JsonValue } from '@/lib/json';

export const PREVIEW_FRAME_SRC = '/editor/preview-frame.html';

function isReady(data: JsonValue): boolean {
  return typeof data === 'object' && data !== null && !Array.isArray(data) && data.__nnzFrameReady === true;
}

export function useFrameDocument(
  frame: Readonly<ShallowRef<HTMLIFrameElement | null>>,
  document: Readonly<Ref<string>>,
): void {
  let ready = false;

  function send(): void {
    frame.value?.contentWindow?.postMessage({ __nnzDocument: document.value }, '*');
  }

  useEventListener(window, 'message', (event: MessageEvent<JsonValue>) => {
    const target = frame.value?.contentWindow;

    if (!target || event.source !== target || !isReady(event.data)) return;

    ready = true;
    send();
  });

  watch(document, () => {
    if (ready) {
      send();
    }
  });
}
