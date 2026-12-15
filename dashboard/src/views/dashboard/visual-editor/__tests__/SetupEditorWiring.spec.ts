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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import type * as WidgetsApi from '@/api/widgets';
import { widgetProjectKey, widgetSamplesKey, type Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import SetupEditor from '../components/SetupEditor.vue';
import WidgetFrame from '../components/WidgetFrame.vue';
import type { ObsFixture } from '../components/obsFixture';
import type { CanvasItem } from '../components/useSceneLayers';
import en from '../i18n/en.json';

const widget = {
  id: 'w1',
  name: 'Feather Alert',
  isEnabled: true,
  settings: {},
  eventSubscriptions: ['follow'],
  obsSetup: { width: 400, height: 300 },
} as unknown as Widget;

const held = vi.hoisted(() => ({ projectReads: 0, sampleReads: 0 }));

const sceneItem = (id: number, name: string, x: number) => ({
  id,
  name,
  visible: true,
  locked: false,
  x,
  y: 0,
  scaleX: 1,
  scaleY: 1,
  rotation: 0,
  align: 5,
  boundsType: 0,
  boundsW: 0,
  boundsH: 0,
  crop: [0, 0, 0, 0],
  kind: 'browser_source',
});

// One widget shown by two browser sources of one scene.
const twoSources = {
  label: 'Two sources',
  canvas: [1920, 1080],
  currentScene: 'Main',
  widgetIds: { 'Alert A': 'w1', 'Alert B': 'w1' },
  sources: [
    {
      name: 'Alert A',
      kind: 'browser_source',
      filters: [],
      size: [400, 300],
    },
    {
      name: 'Alert B',
      kind: 'browser_source',
      filters: [],
      size: [400, 300],
    },
  ],
  groups: [],
  scenes: [{ name: 'Main', items: [sceneItem(1, 'Alert A', 100), sceneItem(2, 'Alert B', 900)] }],
} as const satisfies ObsFixture;

vi.mock('../components/setups', async (original) => ({
  ...(await original<typeof import('../components/setups')>()),
  loadFixture: async () => twoSources,
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: () => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/obs', async () => {
  const { ref: idleRef } = await import('vue');
  const idle = () => ({
    data: idleRef(undefined),
    isPending: idleRef(false),
    isError: idleRef(false),
  });

  return {
    useObsConnectionStatus: () => ({
      data: idleRef({ isEnabled: false }),
      isPending: idleRef(false),
    }),
    useObsInputs: idle,
    useObsScenes: idle,
    useObsSceneLayout: idle,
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

vi.mock('@/api/widgetCode', () => ({
  fetchWidgetProject: async () => {
    held.projectReads += 1;

    return { files: {}, manifest: { entry: 'src/App.vue', dependencies: {} } };
  },
  fetchWidgetSamples: async () => {
    held.sampleReads += 1;

    return { follow: { userName: 'sample' } };
  },
}));

vi.mock('../components/WidgetFrameRun.vue', async () => {
  const { defineComponent: define } = await import('vue');

  return { default: define({ name: 'WidgetFrameRun', template: '<div data-frame-run />' }) };
});

// The canvas shows every item it is given as a marker with the item's id.
vi.mock('../components/SceneCanvas.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      name: 'SceneCanvas',
      props: ['canvas', 'items', 'selected', 'picked', 'placementOf', 'groupOf'],
      emits: ['select', 'pick', 'move', 'resize', 'commit'],
      setup(props, { expose }) {
        expose({ scale: 1 });

        return () => render(
          'div',
          { 'data-scene-canvas': '' },
          (props.items as CanvasItem[]).map((drawn) =>
            render('i', { 'data-canvas-item': drawn.id, 'data-look': drawn.look.type })),
        );
      },
    }),
  };
});

let mounted: VueWrapper | null = null;

beforeEach(async () => {
  held.projectReads = 0;
  held.sampleReads = 0;
  localStorage.clear();
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function openEditor(): Promise<VueWrapper> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { template: '<div />' } }],
  });

  await router.push('/');

  mounted = mount(SetupEditor, {
    props: { setup: 'live' },
    attachTo: document.body,
    global: {
      plugins: [i18n, router, [VueQueryPlugin, { queryClient: new QueryClient() }]],
    },
  });

  await flushPromises();
  await vi.waitFor(() => expect(mounted?.get('[data-ve-scene]').attributes('disabled')).toBeUndefined());
  await flushPromises();

  return mounted;
}

describe('a widget shown by two sources of one scene', () => {
  it('draws one widget layer for each source, the lower one under its own source id', async () => {
    const view = await openEditor();
    const drawn = view.findAll('[data-canvas-item]');

    expect(drawn.map((mark) => mark.attributes('data-canvas-item'))).toEqual(['w1@1', 'w1']);
    expect(drawn.map((mark) => mark.attributes('data-look'))).toEqual(['widget', 'widget']);
  });
});

describe('the canvas frame of a widget', () => {
  async function frames(count: number): Promise<QueryClient> {
    const queryClient = new QueryClient();

    for (let index = 0; index < count; index += 1) {
      mount(WidgetFrame, {
        props: { widget },
        global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
      });
    }

    await flushPromises();

    return queryClient;
  }

  it('reads the source and the samples under the keys the code editor uses, once for two frames', async () => {
    const queryClient = await frames(2);

    expect(queryClient.getQueryData(widgetProjectKey('c1', 'w1'))).toEqual({
      files: {},
      manifest: { entry: 'src/App.vue', dependencies: {} },
    });

    expect(queryClient.getQueryData(widgetSamplesKey('c1'))).toEqual({ follow: { userName: 'sample' } });
    expect(held.projectReads).toBe(1);
    expect(held.sampleReads).toBe(1);
  });
});
