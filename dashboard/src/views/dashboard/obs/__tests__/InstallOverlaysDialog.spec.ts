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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import InstallOverlaysDialog from '../components/InstallOverlaysDialog.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  response: { status: number; ok: boolean };
};

let installAnswer: unknown = null;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    POST: async (): Promise<Answer> => ({
      data: { data: installAnswer },
      response: { status: 200, ok: true },
    }),
    GET: async (): Promise<Answer> => ({
      data: { data: null },
      response: { status: 200, ok: true },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function installed(streamState: string | null): Promise<void> {
  installAnswer = {
    nestedSceneName: null,
    addedToScene: false,
    streamState,
    overlays: [
      {
        key: 'alerts',
        sourceName: 'Alerts',
        outcome: 'Created',
        error: null,
      },
    ],
  };

  mounted = mount(InstallOverlaysDialog, {
    attachTo: document.body,
    props: {
      open: true,
      scenes: [{ name: 'Main', isCurrent: true }],
      overlays: [
        { key: 'alerts', widget: { name: 'Alerts', isAttached: false } },
      ] as never,
    },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  await flushPromises();

  const form = document.body.querySelector('form');

  form?.dispatchEvent(new Event('submit', { cancelable: true, bubbles: true }));
  await flushPromises();
}

describe('InstallOverlaysDialog bulk install warning', () => {
  it('warns for a placed source that is only in the preview and offers Send to stream', async () => {
    await installed('PreviewOnly');

    expect(document.body.querySelector('[data-obs-stream-warning]')).not.toBeNull();
    expect(document.body.querySelector('[data-obs-send-to-stream]')).not.toBeNull();
  });

  it('warns without a button when the scene is not live', async () => {
    await installed('SceneNotLive');

    expect(document.body.querySelector('[data-obs-stream-warning]')).not.toBeNull();
    expect(document.body.querySelector('[data-obs-send-to-stream]')).toBeNull();
  });

  it('shows no warning when the source is on stream', async () => {
    await installed('OnStream');

    expect(document.body.querySelector('[data-install-result="alerts"]')).not.toBeNull();
    expect(document.body.querySelector('[data-obs-stream-warning]')).toBeNull();
  });
});
