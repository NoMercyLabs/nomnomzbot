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

import { keysOf, merge } from '@/lib/array';
import { startFakeApi, unmatched } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp, type PreviewApp } from '@/views/site/home/preview/previewApp';

import { featurePages, type FeatureKey } from '../components/featurePages';

// The text each real page shows once the sample data has filled it: a term, a viewer's name or a permit line
// that comes from the sample records only. A page whose read has no sample answer shows an error line instead.
const shown = {
  chatConsole: 'Chat feed10 messages',
  people: 'A friendly sample viewer',
  permits: 'May use moderation:shoutout',
  automod: 'Level 2',
  blockedTerms: 'free-followers-here',
  chatFilters: 'Spam phrases',
  banned: 'best_viewers_bot',
  reports: 'Keeps pasting a link to a follower shop',
  shoutouts: '66/500',
  adScheduler: 'Chat was quiet',
  greetings: 'Greetings and streaks',
  personality: 'Friendly',
  basics: 'Europe/Amsterdam',
} as const satisfies Partial<Record<FeatureKey, string>>;

const profileTabs = [
  'tab=overview',
  'tab=chat',
  'tab=emotes',
  'tab=moderation',
  'tab=points',
  'tab=data',
  'tab=settings',
] as const;

const listTabs = [
  'view=all',
  'view=moderator',
  'view=vip',
  'view=subscriber',
  'view=regular',
  'view=new',
] as const;

// A page with tabs is opened on every tab too: a visitor clicks through them on the public site.
const otherTabs = {
  people: merge(profileTabs, listTabs),
  permits: profileTabs,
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

const keys = Object.keys(shown) as (keyof typeof shown)[];

// Opening each page once while the file loads moves the cold import out of the tests' own timeouts.
vi.stubGlobal('ResizeObserver', Watcher);
vi.stubGlobal('IntersectionObserver', Watcher);
await Promise.all(keys.map((key) => createPreviewApp(featurePages[key], false).router.isReady()));
vi.unstubAllGlobals();

async function open(path: string): Promise<void> {
  preview = createPreviewApp(path, false);
  preview.app.mount(host as HTMLElement);
  await preview.router.isReady();
}

describe.each(keys)('the %s page of the features page', (key) => {
  it('draws its sample data and asks for nothing the sample lacks', async () => {
    await open(featurePages[key]);

    await vi.waitFor(() => expect(host!.textContent).toContain(shown[key]), { timeout: 8000 });
    await new Promise((resolve) => setTimeout(resolve, 400));

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(preview!.router.currentRoute.value.fullPath).toBe(featurePages[key]);
    expect(unmatched.join('\n')).toBe('');
    expect(fetched).not.toHaveBeenCalled();
  }, 15_000);
});

const tabbed = keysOf(otherTabs).flatMap((key) =>
  otherTabs[key].map((tab) => [key, featurePages[key], tab] as const));

describe.each(tabbed)('the %s page of the features page on its other tabs', (_key, page, tab) => {
  it(`opens ${tab} and asks for nothing the sample lacks`, async () => {
    await open(`${page}&${tab}`);
    await new Promise((resolve) => setTimeout(resolve, 600));

    expect(host!.textContent).not.toMatch(/could not be (loaded|saved)/);
    expect(unmatched.join('\n')).toBe('');
  }, 15_000);
});
