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

// Stoney 2026-12-14: "the initial load time is way too long." The visual editor built every widget in the browser,
// one after another. A canvas of saved widgets now runs the bot's own build, as the OBS source does.
import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, shallowRef } from 'vue';
import { createI18n } from 'vue-i18n';

import { useWidgetPreview, type WidgetPreview } from '../preview/useWidgetPreview';

const loadEsbuild = vi.fn(async () => ({}));

vi.mock('../preview/toolchain', async (original) => ({
  ...(await original<typeof import('../preview/toolchain')>()),
  loadEsbuild: () => loadEsbuild(),
  loadVueRuntime: async () => '/* vue runtime */',
}));

vi.mock('../preview/preview-sdk', async (original) => ({
  ...(await original<typeof import('../preview/preview-sdk')>()),
  loadPreviewSdk: async () => '/* sdk */',
}));

vi.mock('../preview/overlay-theme', () => ({ loadOverlayTheme: async () => '' }));

const BUILT = '(function(){document.getElementById("app").textContent="built by the bot";})();';

afterEach(() => {
  loadEsbuild.mockClear();
});

const OPENED = { 'index.vue': '<template><p>source</p></template>' };
let code: Record<string, string> = OPENED;

afterEach(() => {
  code = OPENED;
});

async function preview(prebuilt?: () => Promise<string>): Promise<WidgetPreview> {
  let made: WidgetPreview | null = null;
  const Host = defineComponent({
    setup() {
      made = useWidgetPreview({
        frame: shallowRef(null),
        entry: 'index.vue',
        language: 'vue',
        snapshot: () => code,
        libraries: [],
        widget: () => ({
          id: 'w1',
          name: 'Now Playing',
          settings: {},
        }),
        eventSubscriptions: [],
        console: { add: () => undefined, clear: () => undefined },
        prebuilt,
      });

      return () => h('div');
    },
  });

  mount(Host, { global: { plugins: [createI18n({
    legacy: false,
    locale: 'en',
    missingWarn: false,
  })] } });

  await flushPromises();

  return made as unknown as WidgetPreview;
}

describe('a preview of a saved widget', () => {
  it('runs the bot build in the frame and never loads the browser compiler', async () => {
    const read = vi.fn(async () => BUILT);
    const shown = await preview(read);

    expect(read).toHaveBeenCalledTimes(1);
    expect(loadEsbuild).not.toHaveBeenCalled();
    expect(shown.srcdoc.value).toContain('built by the bot');
    expect(shown.srcdoc.value).toContain('/* vue runtime */');
    expect(shown.error.value).toBeNull();
  });

  it('builds the code in the browser when the saved build cannot be read', async () => {
    const read = vi.fn(async () => {
      throw new Error('widget build refused');
    });

    await preview(read);

    expect(read).toHaveBeenCalledTimes(1);
    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });

  it('builds in the browser from the first edit on, also after an undo back to the opened code', async () => {
    const read = vi.fn(async () => BUILT);
    const shown = await preview(read);

    code = { 'index.vue': '<template><p>edited</p></template>' };
    shown.refresh();
    await flushPromises();

    expect(loadEsbuild).toHaveBeenCalledTimes(1);

    code = OPENED;
    shown.refresh();
    await flushPromises();

    expect(read).toHaveBeenCalledTimes(1);
    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });

  it('builds the code in the browser when no saved build is given', async () => {
    await preview();

    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });
});
