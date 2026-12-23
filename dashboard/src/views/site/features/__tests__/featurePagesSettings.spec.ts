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

import { featurePages, type FeatureKey } from '../components/featurePages';

// The text each real page shows once the sample data has filled it: a name or a line that comes from the
// sample records only. A page whose read has no sample answer shows an error line instead.
const shown = {
  ownBot: 'Snack Helper',
  guestStar: 'daisy_plays',
  webhooks: 'Stream alerts to the team chat',
  customFeeds: 'Charity drive milestones',
  pickLists: '{list.pick.hype-lines}',
  federation: 'Shared chat bans',
  yourData: 'I am 18 or older (gambling features)',
  eventJournal: 'Incoming raid',
  channelManagement: 'The bot is in your channel',
  featureSwitches: '7TV Emotes',
  resourceLimits: 'TTS characters this month',
  lurk: 'Now lurking',
  whitelist: 'Access given',
  massBan: 'Nothing waiting',
} as const satisfies Partial<Record<FeatureKey, string>>;

// Pages with tabs: every tab opens too and asks for nothing the sample lacks.
const tabs = {
  webhooks: ['inbound', 'hosts'],
  eventJournal: ['tools'],
} as const satisfies Partial<Record<FeatureKey, readonly string[]>>;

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

const keys = keysOf(shown);

// Opening each page once while the file loads moves the cold import out of the tests' own timeouts.
vi.stubGlobal('ResizeObserver', Watcher);
vi.stubGlobal('IntersectionObserver', Watcher);
await Promise.all(keys.map((key) => createPreviewApp(featurePages[key], false).router.isReady()));
vi.unstubAllGlobals();

async function openPage(path: string): Promise<PreviewApp> {
  const opened = createPreviewApp(path, false);

  opened.app.mount(host as HTMLElement);
  await opened.router.isReady();

  return opened;
}

describe.each(keys)('the %s page of the features page', (key) => {
  it('draws its sample data and asks for nothing the sample lacks', async () => {
    preview = await openPage(featurePages[key]);

    await vi.waitFor(() => expect(host!.textContent).toContain(shown[key]), { timeout: 8000 });
    await new Promise((resolve) => setTimeout(resolve, 400));

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(preview.router.currentRoute.value.fullPath).toBe(featurePages[key]);
    expect(unmatched).toEqual([]);
    expect(fetched).not.toHaveBeenCalled();
  }, 15_000);
});

describe('the opened pick list', () => {
  it('holds the entries of the sample list in its editor', async () => {
    preview = await openPage(featurePages.pickLists);

    await vi.waitFor(
      () => expect(host!.querySelector<HTMLTextAreaElement>('#picklist-edit-items')?.value)
        .toContain('Chat, we are cooking now!'),
      { timeout: 8000 },
    );
  }, 15_000);
});

const tabbed = keysOf(tabs).flatMap((key) =>
  tabs[key].map((tab) => ({
    key,
    tab,
    path: `${featurePages[key]}?view=${tab}`,
  })));

describe.each(tabbed)('the $key tab $tab', ({ path }) => {
  it('opens without an error', async () => {
    preview = await openPage(path);

    await new Promise((resolve) => setTimeout(resolve, 800));

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(unmatched).toEqual([]);
  }, 15_000);
});
