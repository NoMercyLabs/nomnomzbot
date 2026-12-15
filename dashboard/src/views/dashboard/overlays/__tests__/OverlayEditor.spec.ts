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
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import type * as CodeScriptsApi from '@/api/codeScripts';
import {
  useSetWidgetEnabled,
  widgetProjectKey,
  widgetSchemaKey,
  type Widget,
} from '@/api/widgets';
import CodeEditor from '@/components/code-editor/CodeEditorWindow.vue';
import type { CompileFeedback, EditorHistoryRunner } from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import OverlayDetail from '../components/OverlayDetail.vue';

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
  lastRuntimeError: null,
  lastRanAt: null,
  createdAt: '2026-01-01T10:00:00Z',
  updatedAt: '2026-01-01T10:00:00Z',
  galleryUpdateAvailable: false,
  isAttached: false,
  isCustomized: false,
} as unknown as Widget;

const manifest = { entry: 'src/App.vue', dependencies: {} };
const files = { 'src/App.vue': '<template><p>hi</p></template>' };

const greetings = {
  slug: 'greetings',
  name: 'Greetings',
  entry: 'index.ts',
  files: { 'index.ts': 'export const hello = 1;' },
};

const held = vi.hoisted(() => ({ keys: [] as string[] }));
// What the bot holds as the saved source, and a gate that keeps the source read pending until a test lets it go.
const bot = vi.hoisted(() => ({
  source: {} as Record<string, string>,
  gate: null as Promise<void> | null,
}));
const calls = vi.hoisted(() => ({
  save: [] as unknown[][],
  rollback: [] as unknown[][],
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/code-editor/CodeEditorWindow.vue', async () => {
  const { defineComponent: define } = await import('vue');

  return {
    default: define({
      name: 'CodeEditor',
      props: [
        'title',
        'files',
        'entry',
        'language',
        'sdkTypes',
        'sdkTypesUnavailable',
        'libraries',
        'widget',
        'fireSamples',
        'fireSamplesError',
        'eventSubscriptions',
        'initialHistory',
        'history',
        'save',
        'previewAction',
        'prebuilt',
      ],
      emits: ['close'],
      template: '<div data-code-editor />',
    }),
  };
});

// Only the network is faked: the bot answers the switch and the list read with the widget list it holds.
vi.mock('@/api/client', () => {
  const answer = async () => ({
    data: { data: [], hasMore: false },
    response: { ok: true, status: 200 },
  });

  return { client: {
    PUT: answer,
    GET: answer,
    use: () => {},
  } };
});

vi.mock('@/api/codeScripts', async (original) => ({
  ...(await original<typeof CodeScriptsApi>()),
  fetchScriptLibraries: async () => [greetings],
}));

vi.mock('@/api/widgetCode', () => ({
  fetchWidgetProject: async () => {
    await bot.gate;

    return { files: bot.source, manifest };
  },
  fetchWidgetSdkTypes: async () => 'declare const NomNomz: unknown;',
  fetchWidgetSamples: async () => ({ follow: { userName: 'sample' } }),
  fetchWidgetVersions: async () => ({
    versions: [
      {
        id: 'v2',
        version: 2,
        validationStatus: 'success',
        isCurrent: true,
      },
      {
        id: 'v1',
        version: 1,
        validationStatus: 'success',
        isCurrent: false,
      },
    ],
    hasMore: false,
  }),
  saveWidgetProject: async (...args: unknown[]): Promise<CompileFeedback> => {
    calls.save.push(args);

    return { ok: true, message: '' };
  },
  rollbackWidget: async (...args: unknown[]): Promise<void> => {
    calls.rollback.push(args);
  },
  runWidgetPreviewAction: async () => ({
    success: true,
    output: null,
    error: null,
    errorCode: null,
    variables: {},
  }),
}));

let mounted: VueWrapper | null = null;
let router: Router;

beforeEach(async () => {
  router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/overlays', component: { template: '<div />' } }],
  });

  await router.push('/app/overlays?id=w1');
  held.keys = [];
  bot.source = files;
  bot.gate = null;
  calls.save = [];
  calls.rollback = [];
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function show(
  keys: string[],
  shown = widget,
  queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } }),
): VueWrapper {
  held.keys = keys;

  mounted = mount(OverlayDetail, {
    props: { widget: shown },
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  return mounted;
}

async function openEditor(view: VueWrapper): Promise<void> {
  await view.get('[data-edit-code]').trigger('click');
  await flushPromises();
}

describe('the overlay page opens the code editor', () => {
  it('has no edit button without widget:write', () => {
    const view = show(['widget:read']);

    expect(view.find('[data-edit-code]').exists()).toBe(false);
  });

  // Stoney 2026-12-08: "a proper link button that allows opening in a new tab or window"
  it('is a link, and its address opens the editor on its own, as in a new tab or after a reload', async () => {
    const first = show(['widget:read', 'widget:write']);
    const address = first.get('a[data-edit-code]').attributes('href')!;

    expect(address).toBe('/app/overlays?id=w1&code=open');
    first.unmount();

    await router.push(address);
    const tab = show(['widget:read', 'widget:write']);

    await flushPromises();
    expect(tab.findComponent(CodeEditor).exists()).toBe(true);

    tab.findComponent(CodeEditor).vm.$emit('close');
    await flushPromises();

    expect(tab.findComponent(CodeEditor).exists()).toBe(false);
    expect(router.currentRoute.value.fullPath).toBe('/app/overlays?id=w1');
  });

  it('keeps the editor shut on that address without widget:write', async () => {
    await router.push('/app/overlays?id=w1&code=open');
    const view = show(['widget:read']);

    await flushPromises();
    expect(view.findComponent(CodeEditor).exists()).toBe(false);
  });

  it('leaves a Ctrl+click to the browser', async () => {
    const view = show(['widget:read', 'widget:write']);

    await view.get('[data-edit-code]').trigger('click', { ctrlKey: true });
    await flushPromises();

    expect(view.findComponent(CodeEditor).exists()).toBe(false);
    expect(router.currentRoute.value.fullPath).toBe('/app/overlays?id=w1');
  });

  // Asking the bot for a build that is not there only delays the first preview.
  it('offers the saved build only for a widget that has one', async () => {
    const built = show(['widget:read', 'widget:write']);

    await openEditor(built);

    expect(built.findComponent(CodeEditor).props('prebuilt')).toBeTypeOf('function');
    built.unmount();

    await router.push('/app/overlays?id=w1');
    const neverBuilt = show(['widget:read', 'widget:write'], { ...widget, activeVersionId: null });

    await openEditor(neverBuilt);

    expect(neverBuilt.findComponent(CodeEditor).props('prebuilt')).toBeUndefined();
  });

  it('opens the editor on the widget files, samples, events and versions', async () => {
    const view = show(['widget:read', 'widget:write']);

    expect(view.findComponent(CodeEditor).exists()).toBe(false);

    await openEditor(view);

    const editor = view.findComponent(CodeEditor);

    expect(editor.props('files')).toEqual(files);
    expect(editor.props('entry')).toBe('src/App.vue');
    expect(editor.props('title')).toBe('Feather Alert');
    expect(editor.props('language')).toBe('vue');
    expect(editor.props('sdkTypes')).toBe('declare const NomNomz: unknown;');
    expect(editor.props('libraries')).toEqual([greetings]);

    expect(editor.props('widget')).toEqual({
      id: 'w1',
      name: 'Feather Alert',
      settings: { width: 400 },
    });

    expect(editor.props('eventSubscriptions')).toEqual(['follow']);
    expect(editor.props('fireSamples')).toEqual({ follow: { userName: 'sample' } });

    const shownVersions = editor.props('initialHistory')?.versions ?? [];

    expect(shownVersions.map((entry: { id: string }) => entry.id)).toEqual([
      'v2',
      'v1',
    ]);
  });

  // A user who leaves by navigation never runs close(), so the cache still holds the source they saw.
  it('opens the current saved source after another save, not the one this tab read earlier', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const first = show(['widget:read', 'widget:write'], widget, queryClient);

    await openEditor(first);
    expect(first.findComponent(CodeEditor).props('files')).toEqual(files);
    first.unmount();

    const newer = { 'src/App.vue': '<template><p>saved elsewhere</p></template>' };

    bot.source = newer;
    await router.push('/app/overlays?id=w1');

    const again = show(['widget:read', 'widget:write'], widget, queryClient);

    await openEditor(again);
    expect(again.findComponent(CodeEditor).props('files')).toEqual(newer);
  });

  it('still opens when a widget switch is flipped while the source loads', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const view = show(['widget:read', 'widget:write'], widget, queryClient);
    let release: () => void = () => {};

    bot.gate = new Promise<void>((done) => (release = done));
    await view.get('[data-edit-code]').trigger('click');
    await flushPromises();

    const switcher = mount(
      defineComponent({
        setup: () => ({ flip: useSetWidgetEnabled(ref('c1')) }),
        template: '<div />',
      }),
      { global: { plugins: [[VueQueryPlugin, { queryClient }]] } },
    );

    await switcher.vm.flip.mutateAsync({ widgetId: 'w1', isEnabled: false });
    release();
    await flushPromises();

    expect(view.findComponent(CodeEditor).exists()).toBe(true);
    expect(view.findComponent(CodeEditor).props('files')).toEqual(files);
    switcher.unmount();
  });

  it('saves the edited files with the manifest and closes back to the page', async () => {
    const view = show(['widget:read', 'widget:write']);

    await openEditor(view);

    const editor = view.findComponent(CodeEditor);
    const edited = { 'src/App.vue': '<template><p>changed</p></template>' };
    const feedback: CompileFeedback = await editor.props('save')(edited);

    expect(calls.save).toEqual([['c1', 'w1', { files: edited, manifest }]]);
    expect(feedback.ok).toBe(true);
    expect(feedback.message).toBe(en.dashboard.overlays.editor.compiled);

    editor.vm.$emit('close');
    await flushPromises();

    expect(view.findComponent(CodeEditor).exists()).toBe(false);
  });

  it('reads the settings form again after a save and after a rollback', async () => {
    const view = show(['widget:read', 'widget:write']);

    await openEditor(view);

    const refresh = vi.spyOn(QueryClient.prototype, 'invalidateQueries');
    const editor = view.findComponent(CodeEditor);
    const history = editor.props('history') as EditorHistoryRunner;
    const form = { queryKey: widgetSchemaKey('c1', 'w1') };
    // The saved source is shared with the canvas and the preview, so it is read again with the form.
    const source = { queryKey: widgetProjectKey('c1', 'w1') };

    await editor.props('save')(files);
    expect(refresh.mock.calls).toEqual([[source], [form]]);

    await history.rollback('v1');
    expect(refresh.mock.calls).toEqual([[source], [form], [source], [form]]);

    refresh.mockRestore();
  });

  it('rolls back through the bot and marks that version as the current one', async () => {
    const view = show(['widget:read', 'widget:write']);

    await openEditor(view);

    const history = view.findComponent(CodeEditor).props('history') as EditorHistoryRunner;
    const outcome = await history.rollback('v1');

    expect(calls.rollback).toEqual([['c1', 'w1', 'v1']]);

    expect(outcome).toEqual({
      ok: true,
      value: {
        hasMore: false,
        versions: [
          {
            id: 'v2',
            version: 2,
            validationStatus: 'success',
            isCurrent: false,
          },
          {
            id: 'v1',
            version: 1,
            validationStatus: 'success',
            isCurrent: true,
          },
        ],
      },
    });
  });
});
