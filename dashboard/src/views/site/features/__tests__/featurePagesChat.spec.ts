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

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { keysOf } from '@/lib/array';
import { startFakeApi, unmatched } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp, type PreviewApp } from '@/views/site/home/preview/previewApp';

import { featurePages } from '../components/featurePages';

// The text each real page shows once the sample has filled it. It comes from the sample records, so a page that
// stopped reading them, or a record that stopped matching, fails here.
const shown = {
  streamInfo: 'ChatBot',
  livePage: 'spam_bot_7',
  vtube: 'Hotkey triggered',
  eventReplies: 'New follower',
  timers: 'Hydrate',
  quotes: 'it compiled on the first try',
  polls: 'Which game next?',
  voiceTriggers: 'bonk',
  trust: 'Score weights',
  queue: 'moss_wizard',
  history: 'toast_goblin',
  roles: 'Ban a viewer',
} as const satisfies Partial<Record<keyof typeof featurePages, string>>;

// jsdom draws nothing, so it has no observers; the pages only need them to exist.
class Watcher {
  observe(): void {}
  unobserve(): void {}
  disconnect(): void {}
}

const fetched = vi.fn<(input: unknown) => Promise<Response>>(async () => Response.json({}));
let stop: (() => void) | null = null;
let preview: PreviewApp | null = null;
let host: HTMLElement | null = null;

beforeEach(() => {
  fetched.mockClear();
  vi.stubGlobal('fetch', fetched);
  vi.stubGlobal('ResizeObserver', Watcher);
  vi.stubGlobal('IntersectionObserver', Watcher);
  unmatched.length = 0;
  stop = startFakeApi();
  host = document.createElement('div');
  document.body.append(host);
});

afterEach(() => {
  preview?.app.unmount();
  preview = null;
  stop?.();
  stop = null;
  host?.remove();
  vi.unstubAllGlobals();
});

// A preview app imports the dashboard frame and its page cold on the first visit; every page is opened once
// while the file loads, where no test timeout runs, so each test measures the page it mounts.
vi.stubGlobal('ResizeObserver', Watcher);
vi.stubGlobal('IntersectionObserver', Watcher);
const keys = keysOf(shown);

await Promise.all(keys.map((key) => createPreviewApp(featurePages[key], false).router.isReady()));
vi.unstubAllGlobals();

async function settle(): Promise<void> {
  await new Promise((resolve) => setTimeout(resolve, 400));
}

describe.each(keys)('the %s feature page', (key) => {
  it('draws the sample data and asks the sample for nothing it does not hold', async () => {
    preview = createPreviewApp(featurePages[key], false);
    preview.app.mount(host as HTMLElement);
    await preview.router.isReady();
    await settle();

    expect(unmatched).toEqual([]);

    await vi.waitFor(() => expect(host!.textContent).toContain(shown[key]), { timeout: 8000 });

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(fetched).not.toHaveBeenCalled();
  }, 20_000);
});
