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

// Every write control of the visual editor shows only to a person the bot lets do that write: widgets need
// widget:write (PUT widgets/{id}/project), OBS layers need obs:control (POST obs/scene-layout/edits). A moderator
// without them sees a read-only editor.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, provide, type Component } from 'vue';

import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import InspectorPanel from '../components/InspectorPanel.vue';
import LayerRow from '../components/LayerRow.vue';
import { providePreviewFires } from '../components/previewFires';
import { createSampleLoops, sampleLoopsKey } from '../components/sampleLoops';
import SceneCanvas from '../components/SceneCanvas.vue';
import {
  CANVAS,
  widgetItem,
  type CanvasItem,
  type ObsLayer,
  type Placement,
  type WidgetMove,
} from '../components/useSceneLayers';
import en from '../i18n/en.json';

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async () => ({
      data: { data: {
        widgetKey: 'alerts',
        name: 'Alerts',
        eventSubscriptions: [],
        fields: [],
      } },
      error: undefined,
      response: { ok: true, status: 200 },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

// What the bot says the person may do in the channel.
const held = vi.hoisted(() => ({ keys: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => true),
    can: (key: string) => held.keys.includes(key),
  }),
}));

vi.mock('../components/WidgetPreviewPanel.vue', () => ({
  default: { template: '<div data-ve-preview-panel />' },
}));

// The widget's page is not under test here: the canvas only needs a box to press on.
vi.mock('../components/WidgetFrame.vue', () => ({
  default: { template: '<div data-ve-frame />' },
}));

const widget = {
  id: 'w1',
  name: 'Alerts',
  isEnabled: true,
  eventSubscriptions: [],
  settings: {},
} as unknown as Widget;

const layer = {
  id: 'l1',
  name: 'Webcam',
  kind: 'source',
  inputKind: 'dshow_input',
  shown: true,
  locked: false,
  widgetId: null,
  frame: null,
  filters: null,
  children: [],
} as const satisfies ObsLayer;

const widgetCanvasItem = widgetItem(widget);
const placement: Placement = widgetCanvasItem.start;

const MODERATOR = ['widget:read', 'obs:scene:read'];
const WIDGET_EDITOR = [...MODERATOR, 'widget:write'];
const OBS_EDITOR = [...MODERATOR, 'obs:control'];

let wrapper: VueWrapper | null = null;

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  held.keys = [];
});

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
});

function mountWith(component: Component, props: Record<string, unknown>) {
  const Host = defineComponent({
    setup() {
      providePreviewFires();
      provide(sampleLoopsKey, createSampleLoops());

      return () => h(component, props);
    },
  });

  wrapper = mount(Host, {
    attachTo: document.body,
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }], i18n],
    },
  });

  return wrapper;
}

function mountRow() {
  return mountWith(LayerRow, {
    row: {
      type: 'widget',
      key: 'w1',
      widget,
    },
    widgetById: new Map<string, Widget>(),
    selected: null,
    picked: [],
    placementOf: () => placement,
  });
}

function mountInspector(selected: 'widget' | 'obs') {
  return mountWith(InspectorPanel, {
    widget: selected === 'widget'
      ? widget
      : null,
    obsLayer: selected === 'obs'
      ? layer
      : null,
    placement,
    changed: true,
    capture: false,
    pickedCount: 2,
    linkedCount: 0,
  });
}

// One press at the canvas origin, where both items sit, then a drag of 400 screen pixels.
async function dragOnCanvas(items: CanvasItem[], canEdit: boolean) {
  const moves: WidgetMove[][] = [];
  const view = mountWith(SceneCanvas, {
    canvas: CANVAS,
    items,
    selected: items[0]?.id ?? null,
    picked: [],
    placementOf: (item: { start: Placement }) => item.start,
    groupOf: (id: string) => [id],
    canEdit: () => canEdit,
    onMove: (list: WidgetMove[]) => moves.push(list),
  });
  const press = view.find('[data-ve-press]').element;

  press.dispatchEvent(new MouseEvent('pointerdown', {
    clientX: 0,
    clientY: 0,
    bubbles: true,
  }));

  press.dispatchEvent(new MouseEvent('pointermove', {
    clientX: 400,
    clientY: 0,
    bubbles: true,
  }));

  press.dispatchEvent(new MouseEvent('pointerup', { bubbles: true }));
  await flushPromises();

  return { view, moves };
}

describe('the layers list', () => {
  it('shows the show/hide eye of a widget only to a person who may write widgets', () => {
    held.keys = MODERATOR;
    mountRow();

    expect(wrapper!.find('[data-ve-layer-toggle]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-layer-widget]').exists()).toBe(true);

    wrapper!.unmount();
    held.keys = WIDGET_EDITOR;
    mountRow();

    expect(wrapper!.find('[data-ve-layer-toggle]').exists()).toBe(true);
  });
});

describe('the inspector', () => {
  it('keeps the layout, reset and link controls of a widget from a person without widget:write', () => {
    held.keys = [...MODERATOR, 'obs:control'];
    mountInspector('widget');

    expect(wrapper!.find('[data-ve-layout]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-reset]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-link-action]').exists()).toBe(false);
  });

  it('says why a moderator can only look, and who can give the right', () => {
    held.keys = MODERATOR;
    mountInspector('widget');

    const reason = wrapper!.get('[data-ve-read-only]').text();

    expect(reason).toBe(en.dashboard.visualEditor.inspector.readOnly);
    expect(reason).toContain('Editor');
  });

  it('shows no read-only reason to a person who may change the layer', () => {
    held.keys = WIDGET_EDITOR;
    mountInspector('widget');

    expect(wrapper!.find('[data-ve-read-only]').exists()).toBe(false);
  });

  it('offers a widget its layout, reset and link controls with widget:write', () => {
    held.keys = WIDGET_EDITOR;
    mountInspector('widget');

    expect(wrapper!.find('[data-ve-layout]').exists()).toBe(true);
    expect(wrapper!.find('[data-ve-reset]').exists()).toBe(true);
    expect(wrapper!.find('[data-ve-link-action]').exists()).toBe(true);
  });

  it('keeps an OBS layer read-only without obs:control, however many widget keys the person holds', () => {
    held.keys = WIDGET_EDITOR;
    mountInspector('obs');

    expect(wrapper!.find('[data-ve-layout]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-reset]').exists()).toBe(false);
  });

  it('offers an OBS layer its layout controls with obs:control', () => {
    held.keys = OBS_EDITOR;
    mountInspector('obs');

    expect(wrapper!.find('[data-ve-layout]').exists()).toBe(true);
  });
});

describe('the canvas', () => {
  it('moves a layer by drag when the person may edit it', async () => {
    const { moves } = await dragOnCanvas([widgetCanvasItem], true);

    expect(moves.length).toBeGreaterThan(0);
    expect(moves.at(-1)?.[0]?.id).toBe(widgetCanvasItem.id);
    expect(moves.at(-1)?.[0]?.x).toBeGreaterThan(0);
  });

  it('moves nothing and shows no resize handle when the person may not edit the layer', async () => {
    const { view, moves } = await dragOnCanvas([widgetCanvasItem], false);

    expect(moves).toEqual([]);
    expect(view.findAll('[data-ve-handle]')).toHaveLength(0);
  });

  it('shows the resize handles of an editable selected layer', async () => {
    const { view } = await dragOnCanvas([widgetCanvasItem], true);

    expect(view.findAll('[data-ve-handle]').length).toBeGreaterThan(0);
  });
});
