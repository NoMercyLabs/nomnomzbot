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
import { mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';

import type { Widget } from '@/api/widgets';
import { i18n } from '@/i18n';

import LayersPanel from '../components/LayersPanel.vue';
import type { ObsReadState } from '../components/obsReadState';
import { widgetItem } from '../components/useSceneLayers';
import en from '../i18n/en.json';

const access = vi.hoisted(() => ({ allowed: true }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => true),
    can: () => access.allowed,
  }),
}));

const placement = widgetItem({
  id: 'w1',
  name: 'Alerts',
  settings: {},
} as unknown as Widget).start;

const states = en.dashboard.visualEditor.layers.obsState;

// Each state that has no scene to show says its own sentence and offers one way on.
const CASES = [
  ['notSetUp', 'setup'],
  ['closed', 'retry'],
  ['bridgeDown', 'setup'],
  ['noScenes', 'retry'],
  ['error', 'retry'],
] as const satisfies readonly (readonly [Exclude<ObsReadState, 'loading' | 'ready'>, 'setup' | 'retry'])[];

let wrapper: VueWrapper | null = null;

beforeEach(() => {
  access.allowed = true;
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
});

function mountPanel(obsState: ObsReadState): VueWrapper {
  wrapper = mount(LayersPanel, {
    props: {
      obsLayers: [],
      added: [],
      others: [],
      widgetById: new Map(),
      obsState,
      selected: null,
      picked: [],
      placementOf: () => placement,
    },
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }], i18n],
    },
  });

  return wrapper;
}

describe('the layers panel while OBS gives no scene', () => {
  it.each(CASES)('%s shows its own sentence and one button that emits %s', async (state, action) => {
    const view = mountPanel(state);
    const note = view.get('[data-ve-obs-state]');
    const buttons = view.findAll('[data-ve-obs-state] button, [data-ve-obs-action]');

    expect(note.text()).toContain(states[state].text);
    expect(buttons).toHaveLength(1);

    await buttons[0]?.trigger('click');

    expect(view.emitted(action)).toHaveLength(1);
  });

  it.each(CASES)('%s keeps its sentence and offers no button to a user without the scene key', (state) => {
    access.allowed = false;

    const view = mountPanel(state);

    expect(view.get('[data-ve-obs-state]').text()).toContain(states[state].text);
    expect(view.find('[data-ve-obs-action]').exists()).toBe(false);
    expect(view.findAll('[data-ve-obs-state] button')).toHaveLength(0);
  });

  it('gives every state a different sentence', () => {
    const sentences = CASES.map(([state]) => states[state].text);

    expect(new Set(sentences).size).toBe(CASES.length);
  });

  it('shows the scene tree and no state note when OBS answered', () => {
    const view = mountPanel('ready');

    expect(view.find('[data-ve-obs-state]').exists()).toBe(false);
    expect(view.find('[data-ve-scene-tree]').exists()).toBe(true);
  });
});
