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

// The recap's preview frame in jsdom, which loads no frame page: these stand in for the page that runs inside it.
import { flushPromises } from '@vue/test-utils';
import { vi } from 'vitest';

import type { JsonObject, JsonValue } from '@/lib/json';

/** A PNG data URL whose header (the IHDR chunk) states the given size; the pixels are not needed to read the size. */
export function pngOf(width: number, height: number): string {
  const bytes = new Uint8Array(24);
  const view = new DataView(bytes.buffer);

  bytes.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a], 0);
  bytes.set([0x49, 0x48, 0x44, 0x52], 12);
  view.setUint32(16, width);
  view.setUint32(20, height);

  return `data:image/png;base64,${btoa(String.fromCharCode(...bytes))}`;
}

/** The message the frame's window sends to the dashboard. */
export function says(source: Window, data: JsonValue): void {
  window.dispatchEvent(new MessageEvent('message', { source, data }));
}

/** The recap frame on the page, and everything the dashboard sent into it. */
export function recapFrame() {
  const frame = document.body.querySelector<HTMLIFrameElement>('[data-preview-frame]')!;
  const target = frame.contentWindow!;
  const sent: JsonObject[] = [];

  vi.spyOn(target, 'postMessage').mockImplementation((message: JsonObject) => {
    sent.push(message);
  });

  return {
    frame,
    target,
    sent,
  };
}

/** The document the dashboard gives the frame once its page is ready. */
export async function frameDocument(shown: ReturnType<typeof recapFrame>): Promise<string> {
  const { target, sent } = shown;

  says(target, { __nnzFrameReady: true });
  await flushPromises();

  return String(sent.find((message) => '__nnzDocument' in message)?.__nnzDocument);
}

/** The running widget says which events it listens for. */
export async function listensFor(target: Window, events: string[]): Promise<void> {
  says(target, { __nnzPreview: { kind: 'subscriptions', events } });
  await flushPromises();
}
