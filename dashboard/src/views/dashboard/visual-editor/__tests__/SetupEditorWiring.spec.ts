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

  const { layoutShowing } = await import('./liveLayout');
  const shared = layoutShowing('w1');

  return {
    useObsConnectionStatus: () => ({
      data: idleRef({ isEnabled: true }),
      isPending: idleRef(false),
    }),
    useObsInputs: idle,
    useObsScenes: idle,
    useObsSceneLayout: () => ({
      data: idleRef(shared),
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

  it('shows the scene tree and no state sentence when OBS is on and the layout answered', async () => {
    const view = await openEditor();

    expect(view.find('[data-ve-scene-tree]').exists()).toBe(true);
    expect(view.find('[data-ve-obs-state]').exists()).toBe(false);
  });
});

describe('scenes of the vertical canvas', () => {
  it('are named in one quiet line where the scene list is, never hidden without a word', async () => {
    const view = await openEditor();

    expect(view.get('[data-ve-hidden-scenes]').text())
      .toBe('1 scene of the vertical canvas is not shown');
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

    expect(queryClient.getQueryData(widgetSamplesKey('c1', 'w1')))
      .toEqual({ follow: { userName: 'sample' } });

    expect(held.projectReads).toBe(1);
    expect(held.sampleReads).toBe(1);
  });
});
