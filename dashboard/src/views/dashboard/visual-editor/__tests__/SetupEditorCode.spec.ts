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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type DOMWrapper, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import type * as CodeScriptsApi from '@/api/codeScripts';
import type * as WidgetsApi from '@/api/widgets';
import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import SetupEditor from '../components/SetupEditor.vue';

const widget = {
  id: 'w1',
  name: 'Feather Alert',
  description: 'Feather Alert description',
  framework: 'vue',
  source: 'first_party',
  isEnabled: true,
  overlayUrl: 'https://bot.example/overlay?widgetId=w1',
  activeVersionId: 'v2',
  galleryItemId: null,
  settings: { width: 400 },
  eventSubscriptions: ['follow'],
  obsSetup: { width: 400, height: 300 },
  lastRuntimeError: null,
  lastRanAt: null,
  createdAt: '2026-01-01T10:00:00Z',
  updatedAt: '2026-01-01T10:00:00Z',
  galleryUpdateAvailable: false,
  isAttached: false,
  isCustomized: false,
} as unknown as Widget;

const projectFiles = { 'src/App.vue': '<template><p>hi</p></template>' };
const held = vi.hoisted(() => ({ files: {} as Record<string, string>, loads: 0 }));

// The first import of the code editor transforms all of it in jsdom, which takes up to half a minute on a cold run.
// The suite pays that once, before the first test, so no test waits on it.
const CHUNK_WAIT_MS = 20_000;
const COLD_IMPORT_MS = 120_000;

// The real code session; the factory runs once, when the chunk is first imported, so `loads` shows when that was.
vi.mock('../components/WidgetCodeSession.vue', async (original) => {
  held.loads += 1;

  return original();
});

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: () => true,
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

// OBS is closed: every read answers nothing and is not pending, so the canvas shows the saved scene collection.
vi.mock('@/api/obs', async () => {
  const { ref: idleRef } = await import('vue');
  const idle = () => ({
    data: idleRef(undefined),
    isPending: idleRef(false),
    isError: idleRef(false),
  });

  const { layoutShowing } = await import('./liveLayout');
  const plain = layoutShowing(null);

  return {
    useObsConnectionStatus: () => ({
      data: idleRef({ isEnabled: true }),
      isPending: idleRef(false),
    }),
    useObsInputs: idle,
    useObsScenes: idle,
    useObsSceneLayout: () => ({
      data: idleRef(plain),
      isPending: idleRef(false),
      isError: idleRef(false),
    }),
  };
});

vi.mock('@/api/obsSources', async () => {
  const { ref: idleRef } = await import('vue');
  const idle = () => ({
    data: idleRef(undefined),
    isPending: idleRef(false),
    isError: idleRef(false),
  });

  return { useObsSceneItems: idle, useObsSourceFilters: idle };
});

vi.mock('@/api/widgets', async (original) => ({
  ...(await original<typeof WidgetsApi>()),
  useWidgets: () => ({ data: ref([widget]) }),
  useWidgetSchema: () => ({ data: ref(undefined) }),
}));

vi.mock('@/api/codeScripts', async (original) => ({
  ...(await original<typeof CodeScriptsApi>()),
  fetchScriptLibraries: async () => [],
}));

vi.mock('@/api/widgetCode', () => ({
  fetchWidgetProject: async () => ({
    files: projectFiles,
    manifest: { entry: 'src/App.vue', dependencies: {} },
  }),
  fetchWidgetSdkTypes: async () => 'declare const NomNomz: unknown;',
  fetchWidgetSamples: async () => ({ follow: { userName: 'sample' } }),
  fetchWidgetBuild: async () => '',
  fetchWidgetVersions: async () => ({ versions: [], hasMore: false }),
  saveWidgetProject: async () => ({ ok: true, message: '' }),
  rollbackWidget: async () => undefined,
  runWidgetPreviewAction: async () => ({
    success: true,
    output: null,
    error: null,
    errorCode: null,
    variables: {},
  }),
}));

// The canvas runs every widget in a frame; here it is a marker that exposes the zoom the footer reads.
vi.mock('../components/SceneCanvas.vue', async () => {
  const { defineComponent: define } = await import('vue');

  return {
    default: define({
      name: 'SceneCanvas',
      props: ['canvas', 'items', 'selected', 'picked', 'placementOf', 'groupOf'],
      emits: ['select', 'pick', 'move', 'resize', 'commit'],
      setup(_props, { expose }) {
        expose({ scale: 1 });

        return {};
      },
      template: '<div data-scene-canvas />',
    }),
  };
});

// Monaco does not run in jsdom: the workspace answers with the files the test holds and draws the preview slot.
vi.mock('@/components/code-editor/CodeEditorWorkspace.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      name: 'CodeEditorWorkspace',
      props: ['files', 'entry', 'language'],
      emits: ['save', 'edit', 'fireEvent', 'closeEvent'],
      setup(_props, { expose, slots }) {
        expose({
          snapshot: () => held.files,
          replaceFiles: () => undefined,
          showConsole: () => undefined,
          fixAll: async () => undefined,
          reveal: async () => undefined,
        });

        return () => render('div', { 'data-workspace': '' }, slots.aside?.());
      },
    }),
  };
});

// The one preview block, in the code window and in the inspector: it names the widget it was given.
vi.mock('@/components/code-editor/preview/WidgetPreviewPane.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      name: 'WidgetPreviewPane',
      props: ['widget', 'entry'],
      setup(props, { expose }) {
        expose({
          schedule: () => undefined,
          applySettings: () => undefined,
          fire: () => undefined,
          refresh: () => undefined,
        });

        return () => render('div', { 'data-widget-preview': props.widget?.id });
      },
    }),
  };
});

let mounted: VueWrapper | null = null;
let router: Router;

beforeAll(async () => {
  await import('@/views/dashboard/overlays/components/WidgetCodeEditor.vue');
}, COLD_IMPORT_MS);

beforeEach(async () => {
  router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      {
        path: '/app/overlays',
        name: 'dashboard-overlays',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push('/');
  held.files = { ...projectFiles };
  localStorage.clear();
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function buttonByText(text: string): HTMLButtonElement | undefined {
  return Array.from(document.body.querySelectorAll('button'))
    .find((button) => button.textContent?.trim() === text);
}

async function open(): Promise<VueWrapper> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(SetupEditor, {
    props: { setup: 'live' },
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();
  // The saved scene collection is a separate chunk; picking its first scene clears the widgets added before it.
  await vi.waitFor(() => expect(mounted?.get('[data-ve-scene]').attributes('disabled')).toBeUndefined());

  return mounted;
}

// Adds the widget to the canvas, which also selects it.
async function selectWidget(view: VueWrapper): Promise<void> {
  await view.get('[data-ve-add-toggle]').trigger('click');
  await view.get('[data-ve-layer-add]').trigger('click');
  await flushPromises();
}

function segment(view: VueWrapper, label: string): DOMWrapper<Element> {
  const found = view.findAll('[data-ve-mode] [data-segment]')
    .find((item) => item.text() === label);

  if (!found)
    throw new Error(`No ${label} segment`);

  return found;
}

async function toCode(view: VueWrapper): Promise<void> {
  await segment(view, 'Code').trigger('click');
  await flushPromises();
}

// The code editor is a separate chunk that opens the widget from the bot, so it arrives a moment after the click.
async function toOpenEditor(view: VueWrapper): Promise<void> {
  await toCode(view);

  await vi.waitFor(
    () => expect(view.find('[data-code-editor-window]').exists()).toBe(true),
    { timeout: CHUNK_WAIT_MS },
  );

  await flushPromises();
}

function xField(view: VueWrapper): HTMLInputElement {
  return view.get<HTMLInputElement>('[data-ve-field="x"]').element;
}

describe('code mode in the visual editor', () => {
  // The first test of the file: the chunk has not been imported by anything before it.
  it('loads the code chunk when the viewer hovers the mode switch, before any click', async () => {
    const view = await open();

    expect(held.loads).toBe(0);

    await view.get('[data-ve-mode]').trigger('pointerenter');
    await vi.waitFor(() => expect(held.loads).toBe(1), { timeout: CHUNK_WAIT_MS });

    expect(view.find('[data-code-editor-window]').exists()).toBe(false);
    expect(view.find('[data-scene-canvas]').exists()).toBe(true);
  });

  it('is the page itself: one header, one Close, no window over the editor', async () => {
    const view = await open();

    await selectWidget(view);
    await toOpenEditor(view);

    const root = view.get('[data-visual-editor]');
    const closes = Array.from(root.element.querySelectorAll('button'))
      .filter((button) => button.textContent?.trim() === 'Close');

    expect(root.findAll('header')).toHaveLength(1);
    expect(closes).toHaveLength(1);
    expect(root.find('[data-code-editor-window]').exists()).toBe(true);
    expect(root.get('[data-code-editor-window]').classes()).not.toContain('fixed');
    expect(root.find('[data-editor-close]').exists()).toBe(false);
  });

  it('takes the canvas and the design panels off the page', async () => {
    const view = await open();

    await selectWidget(view);

    expect(view.find('[data-scene-canvas]').exists()).toBe(true);
    expect(view.find('[data-ve-inspector]').exists()).toBe(true);

    await toCode(view);

    expect(view.find('[data-scene-canvas]').exists()).toBe(false);
    expect(view.find('[data-ve-inspector]').exists()).toBe(false);
    expect(view.find('[data-ve-layers]').exists()).toBe(false);
  });

  it('keeps the scene, the selection, a moved box and its undo steps for the way back', async () => {
    const view = await open();

    await selectWidget(view);

    const sceneBefore = view.get<HTMLInputElement>('[data-ve-scene]').text();
    const original = xField(view).value;

    await view.get('[data-ve-field="x"]').setValue('321');
    await flushPromises();

    expect(xField(view).value).toBe('321');

    await toCode(view);
    await segment(view, 'Designer').trigger('click');
    await flushPromises();

    expect(view.get('[data-ve-inspector] h2').text()).toBe('Feather Alert');
    expect(xField(view).value).toBe('321');
    expect(view.get('[data-ve-scene]').text()).toBe(sceneBefore);

    document.body.dispatchEvent(new KeyboardEvent('keydown', {
      key: 'z',
      ctrlKey: true,
      bubbles: true,
    }));

    await flushPromises();

    expect(xField(view).value).toBe(original);
  });

  it('shows the same preview block for the selected widget in both modes', async () => {
    const view = await open();

    await selectWidget(view);

    const inDesign = view.get('[data-ve-inspector] [data-widget-preview]');

    expect(inDesign.attributes('data-widget-preview')).toBe('w1');

    await toOpenEditor(view);

    const inCode = view.get('[data-code-editor-window] [data-widget-preview]');

    expect(inCode.attributes('data-widget-preview')).toBe('w1');
  });

  it('says why when no widget is picked', async () => {
    const view = await open();

    await toCode(view);

    expect(view.find('[data-ve-code-state]').exists()).toBe(true);
    expect(view.find('[data-code-editor-window]').exists()).toBe(false);
  });
});

describe('leaving code mode with unsaved code', () => {
  async function editedCode(): Promise<VueWrapper> {
    const view = await open();

    await selectWidget(view);
    await toOpenEditor(view);

    held.files = { 'src/App.vue': '<template><p>changed</p></template>' };

    return view;
  }

  it('asks before Close leaves the page, and leaves when the edits are discarded', async () => {
    const view = await editedCode();

    await view.get('[data-ve-close]').trigger('click');
    await flushPromises();

    expect(document.body.textContent).toContain('Unsaved changes');
    expect(router.currentRoute.value.path).toBe('/');

    buttonByText('Discard changes')?.click();
    await flushPromises();

    expect(router.currentRoute.value.name).toBe('dashboard-overlays');
  });

  it('asks before the Designer switch, and stays in code when the viewer keeps editing', async () => {
    const view = await editedCode();

    await segment(view, 'Designer').trigger('click');
    await flushPromises();

    expect(document.body.textContent).toContain('Unsaved changes');

    buttonByText('Keep editing')?.click();
    await flushPromises();

    expect(view.find('[data-scene-canvas]').exists()).toBe(false);
    expect(view.find('[data-code-editor-window]').exists()).toBe(true);
  });

  it('goes back to the designer once the edits are discarded', async () => {
    const view = await editedCode();

    await segment(view, 'Designer').trigger('click');
    await flushPromises();

    buttonByText('Discard changes')?.click();
    await flushPromises();

    expect(view.find('[data-scene-canvas]').exists()).toBe(true);
    expect(view.find('[data-code-editor-window]').exists()).toBe(false);
  });

  it('leaves without asking when nothing was edited', async () => {
    const view = await open();

    await selectWidget(view);
    await toOpenEditor(view);
    await view.get('[data-ve-close]').trigger('click');
    await flushPromises();

    expect(document.body.textContent).not.toContain('Unsaved changes');
    expect(router.currentRoute.value.name).toBe('dashboard-overlays');
  });
});
