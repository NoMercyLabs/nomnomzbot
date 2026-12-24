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

import type { ObsConnection, ObsState } from '@/api/obs';
import { i18n } from '@/i18n';

import ObsConnectionBar from '../components/ObsConnectionBar.vue';
import OutputsPanel from '../components/OutputsPanel.vue';
import en from '../i18n/en.json';

const held = vi.hoisted(() => ({ keys: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async () => ({
      data: { data: {} },
      response: { status: 200, ok: true },
    }),
  },
}));

const state = {
  currentScene: 'Main',
  streaming: false,
  recording: false,
} as unknown as ObsState;

const connection = {
  isEnabled: true,
  mode: 'direct',
  host: 'localhost',
  port: 4455,
  lastError: null,
} as unknown as ObsConnection;

let mounted: VueWrapper | null = null;

beforeEach(() => {
  held.keys = [];
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function plugins(): unknown[] {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  return [i18n, [VueQueryPlugin, { queryClient }]];
}

async function openOutputs(keys: string[]): Promise<VueWrapper> {
  held.keys = keys;

  mounted = mount(OutputsPanel, {
    attachTo: document.body,
    props: {
      channelId: 'c1',
      state,
      virtualCam: false,
      streamTimer: '',
      recordTimer: '',
      panelState: 'ready',
      offline: false,
    },
    global: { plugins: plugins() as never },
  });

  await flushPromises();

  return mounted;
}

async function openConnection(keys: string[]): Promise<VueWrapper> {
  held.keys = keys;

  mounted = mount(ObsConnectionBar, {
    attachTo: document.body,
    props: {
      connection,
      bridge: null,
      unreachable: false,
      panelState: 'ready',
    },
    global: { plugins: plugins() as never },
  });

  await flushPromises();

  return mounted;
}

describe('OBS shows only what the person may use', () => {
  // A control a moderator can never use is not shown to them (Stoney 2026-11-18).
  it('shows the output state but no start buttons without obs:control:broadcast', async () => {
    const view = await openOutputs(['obs:control']);

    expect(view.find('[data-output="streaming"]').exists()).toBe(true);
    expect(view.find('[data-output="streaming"] [data-act="start"]').exists()).toBe(false);
    expect(view.find('[data-output="recording"] [data-act="start"]').exists()).toBe(false);
  });

  it('shows the start buttons with obs:control:broadcast', async () => {
    const view = await openOutputs(['obs:control', 'obs:control:broadcast']);

    expect(view.find('[data-output="streaming"] [data-act="start"]').exists()).toBe(true);
    expect(view.find('[data-output="recording"] [data-act="start"]').exists()).toBe(true);
    expect(view.text()).not.toContain(en.dashboard.obs.needsBroadcast);
  });

  it('says why the stream and record buttons are missing without obs:control:broadcast', async () => {
    const view = await openOutputs(['obs:control']);

    expect(view.get('[data-obs-needs-broadcast]').text()).toBe(en.dashboard.obs.needsBroadcast);
  });

  it('offers Edit connection, and through it the form, only with obs:config:write', async () => {
    const reader = await openConnection(['obs:config:read']);

    expect(reader.find('[data-obs-edit-connection]').exists()).toBe(false);

    reader.unmount();
    mounted = null;

    const writer = await openConnection(['obs:config:read', 'obs:config:write']);

    await writer.get('[data-obs-edit-connection]').trigger('click');
    await flushPromises();

    expect(document.querySelector('[role="dialog"] [data-obs-host]')).not.toBeNull();
  });
});
