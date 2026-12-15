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

// The visual editor's Test buttons fire a sample into the widget's frame on the canvas and never call the bot:
// the bot's test-event endpoint reaches the live overlay in OBS.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, provide } from 'vue';

import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import InspectorPanel from '../components/InspectorPanel.vue';
import { providePreviewFires } from '../components/previewFires';
import { createSampleLoops, sampleLoopsKey } from '../components/sampleLoops';

type Call = {
  method: string;
  path: string;
};

const calls = vi.hoisted(() => [] as Call[]);

// The schema the bot declares for the Music Player: one select field with a label and option words.
const schema = vi.hoisted(() => ({
  widgetKey: 'music_player',
  name: 'Music Player',
  eventSubscriptions: [],
  fields: [
    {
      key: 'position',
      label: { text: 'Screen side' },
      type: 'select',
      group: { text: 'Look' },
      default: 'left',
      options: [{ value: 'left', label: { text: 'Left side' } }],
    },
  ],
}));

function record(method: string) {
  return async (path: string) => {
    calls.push({ method, path });

    return {
      data: path.endsWith('settings-schema')
        ? { data: schema }
        : { delivered: true },
      error: undefined,
      response: { ok: true, status: 200 },
    };
  };
}

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: record('GET'),
    PUT: record('PUT'),
    POST: record('POST'),
    PATCH: record('PATCH'),
    DELETE: record('DELETE'),
  },
}));

// The preview reads the widget's source and the bot's sample events; these tests are about the Test buttons only.
vi.mock('../components/WidgetPreviewPanel.vue', () => ({
  default: { template: '<div data-ve-preview-panel />' },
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

beforeEach(() => {
  held.keys = ['widget:read', 'widget:write'];
});

const widget = {
  id: 'w1',
  name: 'Alerts',
  eventSubscriptions: ['channel.follow', 'channel.raid'],
  settings: {},
} as unknown as Widget;

const music = {
  id: 'w2',
  name: 'Music Player',
  eventSubscriptions: [],
  settings: {
    position: 'left',
    showIndicator: false,
    accentColor: '#E00047',
    events: ['channel.follow', 'channel.raid'],
  },
} as unknown as Widget;

let wrapper: VueWrapper | null = null;

function mountInspector(onFrame: boolean, shown: Widget = widget) {
  const fired: string[] = [];
  const loops = createSampleLoops();

  function frame(type: string): void {
    fired.push(type);
  }

  const Host = defineComponent({
    setup() {
      const fires = providePreviewFires();

      provide(sampleLoopsKey, loops);

      if (onFrame) {
        fires.register(shown.id, frame);
      }

      return () => h(InspectorPanel, {
        widget: shown,
        obsLayer: null,
        placement: null,
        changed: false,
        capture: false,
        pickedCount: 0,
        linkedCount: 0,
      });
    },
  });

  wrapper = mount(Host, {
    attachTo: document.body,
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }], i18n],
    },
  });

  return { fired, loops };
}

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
  calls.length = 0;
});

describe('visual editor Test buttons', () => {
  it('fire the clicked event into the widget frame once and send nothing to the bot', async () => {
    const { fired } = mountInspector(true);
    const buttons = wrapper!.findAll('[data-ve-test]');

    expect(buttons).toHaveLength(2);

    await buttons[1]!.trigger('click');
    await flushPromises();

    expect(fired).toEqual(['channel.raid']);
    expect(calls.filter((call) => call.method !== 'GET')).toEqual([]);
    expect(calls.some((call) => call.path.includes('test-event'))).toBe(false);
  });

  it('are off when the widget has no frame on the canvas, and a click sends nothing', async () => {
    mountInspector(false);
    const button = wrapper!.find('[data-ve-test]');

    expect(button.attributes('disabled')).toBeDefined();

    await button.trigger('click');
    await flushPromises();

    expect(calls.filter((call) => call.method !== 'GET')).toEqual([]);
  });

  it('are not offered, nor are the settings, to a person who may not read widgets', () => {
    held.keys = [];
    mountInspector(true);

    expect(wrapper!.find('[data-ve-test]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-loop]').exists()).toBe(false);
    expect(wrapper!.find('[data-ve-settings]').exists()).toBe(false);
  });
});

describe('visual editor settings', () => {
  it('reads each setting in words with its own look, never a raw key or a raw value', async () => {
    mountInspector(true, music);
    await flushPromises();
    const settings = wrapper!.find('[data-ve-settings]');
    const text = settings.text();

    // The schema names "position" and its value; the keys it does not name read as words.
    expect(text).toContain('Screen side');
    expect(text).toContain('Left side');
    expect(text).toContain('Show indicator');
    expect(text).toContain('Accent color');
    expect(text).not.toMatch(/position|showIndicator|accentColor|false/);

    const flag = settings.find('[data-ve-setting="showIndicator"] [role="switch"]');

    expect(flag.attributes('aria-checked')).toBe('false');

    expect(settings.find('[data-ve-setting="accentColor"] [data-ve-swatch]').attributes('style'))
      .toContain('background-color: rgb(224, 0, 71)');

    expect(settings.findAll('[data-ve-setting="events"] [data-ve-chip]').map((chip) => chip.text()))
      .toEqual(['channel.follow', 'channel.raid']);
  });
});

describe('visual editor loop switch', () => {
  it('starts off and turns the selected widget loop on and off again', async () => {
    const { loops } = mountInspector(true);
    const loop = wrapper!.find('[data-ve-loop] button[role="switch"]');

    expect(loop.attributes('aria-checked')).toBe('false');
    expect(loops.isOn(widget.id)).toBe(false);

    await loop.trigger('click');
    await flushPromises();

    expect(loops.isOn(widget.id)).toBe(true);
    expect(loop.attributes('aria-checked')).toBe('true');

    await loop.trigger('click');
    await flushPromises();

    expect(loops.isOn(widget.id)).toBe(false);
  });
});
