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

const loadEsbuild = vi.fn<() => Promise<object>>(async () => ({}));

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

const frame = document.createElement('iframe');

async function preview(
  prebuilt?: () => Promise<string>,
  edited?: () => boolean,
): Promise<WidgetPreview> {
  let made: WidgetPreview | null = null;
  const Host = defineComponent({
    setup() {
      made = useWidgetPreview({
        frame: shallowRef(frame),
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
        edited,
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
    const read = vi.fn<() => Promise<string>>(async () => BUILT);
    const shown = await preview(read);

    expect(read).toHaveBeenCalledTimes(1);
    expect(loadEsbuild).not.toHaveBeenCalled();
    expect(shown.srcdoc.value).toContain('built by the bot');
    expect(shown.srcdoc.value).toContain('/* vue runtime */');
    expect(shown.error.value).toBeNull();
  });

  it('builds the code in the browser when the saved build cannot be read', async () => {
    const read = vi.fn<() => Promise<string>>(async () => {
      throw new Error('widget build refused');
    });

    await preview(read);

    expect(read).toHaveBeenCalledTimes(1);
    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });

  it('builds in the browser from the first edit on, also after an undo back to the opened code', async () => {
    const read = vi.fn<() => Promise<string>>(async () => BUILT);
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

  // The pane mounts again each time its tool window opens, so it can open on code that is edited and not saved.
  it('builds the code in the browser when it opens on unsaved edits', async () => {
    const read = vi.fn<() => Promise<string>>(async () => BUILT);

    await preview(read, () => true);

    expect(read).not.toHaveBeenCalled();
    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });

  // The saved build has no source map: its line numbers are of the compiled script, not of the author's file.
  it('names no source line for an error of the saved build', async () => {
    document.body.append(frame);
    const shown = await preview(async () => BUILT);

    const entry = {
      kind: 'error',
      message: 'boom',
      stack: 'Error: boom\n    at about:srcdoc:900:4',
    };
    const reported = new MessageEvent('message', { source: frame.contentWindow, data: { __nnzPreview: entry } });

    window.dispatchEvent(reported);

    frame.remove();

    expect(shown.error.value?.message).toContain('boom');
    expect(shown.error.value?.where).toBeNull();
  });

  it('builds the code in the browser when no saved build is given', async () => {
    await preview();

    expect(loadEsbuild).toHaveBeenCalledTimes(1);
  });
});
