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

// Stoney 2026-12-23, about the picture of a recap: "This is not my personal stream recap." The dialog drew the
// recap that ships with the bot; it now runs the widget the channel saved.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { StreamRecap } from '@/api/streamRecaps';
import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import RecapPreview from '../RecapPreview.vue';
import { frameDocument, listensFor, recapFrame } from './recapFrameFake';

type Options = { params: { path: { channelId: string; widgetId: string } } };

const get = vi.hoisted(() => vi.fn<(path: string, options: Options) => Promise<object>>());

vi.mock('@/api/client', () => ({ client: { use: () => undefined, GET: get } }));

vi.mock('@/components/code-editor/preview/toolchain', async (original) => ({
  ...(await original<typeof import('@/components/code-editor/preview/toolchain')>()),
  loadVueRuntime: async () => '/* vue runtime */',
}));

vi.mock('@/components/code-editor/preview/preview-sdk', async (original) => ({
  ...(await original<typeof import('@/components/code-editor/preview/preview-sdk')>()),
  loadPreviewSdk: async () => '/* sdk */',
}));

vi.mock('@/components/code-editor/preview/overlay-theme', () => ({ loadOverlayTheme: async () => '' }));

const BUILT = '(function(){document.getElementById("app").textContent="my own recap";})();';
const PROJECT = {
  files: { 'index.vue': '<template><p>source</p></template>' },
  manifest: { entry: 'index.vue', dependencies: {} },
};
const settings = {
  layout: 'credits',
  roll: true,
  holdSeconds: 1,
  showBits: false,
};

const widget = {
  id: 'w-mine',
  name: 'Raid Recap',
  framework: 'vue',
  isEnabled: true,
  eventSubscriptions: ['raid_recap.show'],
  settings,
} as unknown as Widget;

const recap = {
  streamId: 's1',
  stats: { stream: { id: 's1' }, topChatters: [{ name: 'TestChatter', count: 12 }] },
} as unknown as StreamRecap;

const ok = { ok: true, status: 200 };

let wrapper: VueWrapper | undefined;

async function draw(): Promise<VueWrapper> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  wrapper = mount(RecapPreview, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    props: {
      channelId: 'c1',
      widget,
      recap,
      size: { width: 2560, height: 1440 },
    },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();

  return wrapper;
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });

  get.mockImplementation(async (path) =>
    path.endsWith('/build')
      ? { data: BUILT, response: ok }
      : { data: { data: PROJECT }, response: ok });
});

afterEach(() => {
  wrapper?.unmount();
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
  get.mockReset();
});

describe('the recap preview runs the recap widget the channel saved', () => {
  it('reads the project and the build of that widget and runs the build', async () => {
    await draw();
    const page = await frameDocument(recapFrame());

    expect(get.mock.calls.map(([, options]) => options.params.path)).toEqual([
      expect.objectContaining({ channelId: 'c1', widgetId: 'w-mine' }),
      expect.objectContaining({ channelId: 'c1', widgetId: 'w-mine' }),
    ]);

    expect(page).toContain('my own recap');
  });

  it('gives the widget its saved settings, held still and fitted to the picture', async () => {
    await draw();
    const page = await frameDocument(recapFrame());

    expect(page).toContain('"showBits":false');
    expect(page).toContain('"roll":false');
    expect(page).toContain('"fit":true');
    expect(page).toContain('"holdSeconds":86400');

    expect(settings).toEqual({
      layout: 'credits',
      roll: true,
      holdSeconds: 1,
      showBits: false,
    });
  });

  it('gives the page the numbers of this recap', async () => {
    await draw();

    expect(await frameDocument(recapFrame())).toContain('TestChatter');
  });

  it('shows the recap only once the widget listens for it', async () => {
    const drawn = await draw();
    const { target, sent } = recapFrame();

    await listensFor(target, ['channel.follow']);

    expect(sent).toEqual([]);
    expect(drawn.find('[data-recap-loading]').exists()).toBe(true);

    await listensFor(target, ['raid_recap.show']);

    expect(sent).toEqual([{ __nnzFire: { type: 'raid_recap.show', data: { stream: { id: 's1' } } } }]);
    expect(drawn.find('[data-recap-loading]').exists()).toBe(false);
  });

  it('says why when the widget cannot be read', async () => {
    get.mockResolvedValue({
      error: { message: 'Widget not found.' },
      response: { ok: false, status: 404 },
    });

    const drawn = await draw();

    expect(drawn.text()).toContain(en.dashboard.analytics.recaps.previewFailed);
    expect(drawn.find('[data-preview-frame]').exists()).toBe(false);
  });
});
