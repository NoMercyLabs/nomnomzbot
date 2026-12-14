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

// In Code mode the left panel is the picked widget's file viewer: its files as the code editor's tree, read only,
// and the file picked there is the one the code view shows.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, ref } from 'vue';

import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import WidgetFilesPanel from '../components/WidgetFilesPanel.vue';
import { useWidgetFiles } from '../components/useWidgetFiles';

const projects = vi.hoisted(() => ({
  w1: {
    manifest: {
      entry: 'src/index.ts',
      kind: 'widget',
      framework: 'vue',
    },
    files: {
      'src/index.ts': 'mount()',
      'src/App.vue': '<template />',
      'src/parts/Row.vue': '<li />',
    },
  },
  w2: {
    manifest: {
      entry: 'main.js',
      kind: 'widget',
      framework: 'vanilla',
    },
    files: { 'main.js': 'go()', 'style.css': 'p {}' },
  },
}));

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (_path: string, init: { params: { path: { widgetId: 'w1' | 'w2' } } }) => ({
      data: { data: projects[init.params.path.widgetId] },
      error: undefined,
      response: { ok: true, status: 200 },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

const alerts = { id: 'w1', name: 'Alerts' } as unknown as Widget;
const music = { id: 'w2', name: 'Music' } as unknown as Widget;

let wrapper: VueWrapper | null = null;

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
});

async function mountFiles() {
  const widget = ref<Widget | null>(alerts);
  let files: ReturnType<typeof useWidgetFiles> | null = null;

  const Host = defineComponent({
    setup() {
      const state = useWidgetFiles(widget);

      files = state;

      return () => h(WidgetFilesPanel, {
        widget: widget.value,
        paths: state.paths.value,
        active: state.active.value,
        entry: state.entry.value,
        onSelect: state.select,
      });
    },
  });

  wrapper = mount(Host, {
    attachTo: document.body,
    global: { plugins: [[VueQueryPlugin, { queryClient: new QueryClient() }], i18n] },
  });

  await flushPromises();

  return {
    widget,
    files: files as unknown as ReturnType<typeof useWidgetFiles>,
    view: wrapper,
  };
}

describe('the code mode file viewer', () => {
  it('lists every file of the picked widget and opens its entry file first', async () => {
    const { files, view } = await mountFiles();
    const names = view.findAll('[data-editor-file]').map((row) => row.attributes('title'));

    expect(names.sort()).toEqual(['src/App.vue', 'src/index.ts', 'src/parts/Row.vue']);
    expect(files.active.value).toBe('src/index.ts');
    expect(files.text.value).toBe('mount()');
  });

  it('shows the file picked in the panel', async () => {
    const { files, view } = await mountFiles();

    await view.find('[data-editor-file][title="src/App.vue"]').trigger('click');

    expect(files.active.value).toBe('src/App.vue');
    expect(files.text.value).toBe('<template />');
    expect(view.find('[data-editor-file][title="src/App.vue"]').attributes('aria-current')).toBe('page');
  });

  it('never offers to rename, delete or drop files: the prototype changes no widget', async () => {
    const { view } = await mountFiles();

    expect(view.findAll('[data-editor-file-rename]')).toHaveLength(0);
    expect(view.findAll('[data-editor-file-delete]')).toHaveLength(0);
    expect(view.text()).not.toContain(i18n.global.t('codeEditor.labels.dropFilesHint'));
  });

  it('switches to the next widget\'s files and its entry file when another widget is picked', async () => {
    const { widget, files, view } = await mountFiles();

    await view.find('[data-editor-file][title="src/App.vue"]').trigger('click');
    widget.value = music;
    await flushPromises();

    const names = view.findAll('[data-editor-file]').map((row) => row.attributes('title'));

    expect(names.sort()).toEqual(['main.js', 'style.css']);
    expect(files.active.value).toBe('main.js');
    expect(files.text.value).toBe('go()');
  });
});
