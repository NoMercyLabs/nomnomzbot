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

import { startFakeApi, unmatched } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp, type PreviewApp } from '@/views/site/home/preview/previewApp';

import { featurePages, type FeatureKey } from '../components/featurePages';

// The text each real page shows once the sample data has filled it: a title, a name or a number that comes
// from the sample records only. A page whose read has no sample answer shows an error line instead.
const shown = {
  games: '23 players',
  giveaways: 'Spring emote raffle',
  leaderboards: 'Ranks by',
  builtins: 'Follow age',
  mediaShare: 'Cozy lo-fi stream beats',
  sounds: 'Airhorn',
  scripts: 'Welcome the raiders',
  recap: 'Friday build night',
  streamDeck: 'Stream Deck',
  supporters: 'toast_goblin',
  discord: 'Crumb Crew',
  visualEditor: 'Webcam',
} as const satisfies Partial<Record<FeatureKey, string>>;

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

const keys = Object.keys(shown) as (keyof typeof shown)[];

// Opening each page once while the file loads moves the cold import out of the tests' own timeouts.
vi.stubGlobal('ResizeObserver', Watcher);
vi.stubGlobal('IntersectionObserver', Watcher);
await Promise.all(keys.map((key) => createPreviewApp(featurePages[key], false).router.isReady()));
vi.unstubAllGlobals();

describe.each(keys)('the %s page of the features page', (key) => {
  it('draws its sample data and asks for nothing the sample lacks', async () => {
    preview = createPreviewApp(featurePages[key], false);
    preview.app.mount(host as HTMLElement);
    await preview.router.isReady();

    await vi.waitFor(() => expect(host!.textContent).toContain(shown[key]), { timeout: 8000 });
    await new Promise((resolve) => setTimeout(resolve, 400));

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(preview.router.currentRoute.value.fullPath).toBe(featurePages[key]);
    expect(unmatched).toEqual([]);
    expect(fetched).not.toHaveBeenCalled();
  }, 15_000);
});
