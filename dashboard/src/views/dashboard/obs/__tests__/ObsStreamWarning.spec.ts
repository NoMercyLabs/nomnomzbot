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

import ObsStreamWarning from '../components/ObsStreamWarning.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const posts: { path: string; body: unknown }[] = [];
let liveState: string | null = null;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    POST: async (path: string, options?: { body?: unknown }): Promise<Answer> => {
      posts.push({ path, body: options?.body });
      liveState = 'OnStream';

      return { data: { data: 'OnStream' }, response: { status: 200, ok: true } };
    },
    GET: async (): Promise<Answer> => ({
      data: { data: liveState },
      response: { status: 200, ok: true },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  posts.length = 0;
  liveState = null;
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function show(state: string | null): Promise<VueWrapper> {
  mounted = mount(ObsStreamWarning, {
    attachTo: document.body,
    props: { sourceName: 'NomNomzBot - Overlays', state: state as never },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  await flushPromises();

  return mounted;
}

describe('ObsStreamWarning', () => {
  it('warns that the Studio Mode transition is needed and offers Send to stream', async () => {
    liveState = 'PreviewOnly';
    const view = await show('PreviewOnly');

    expect(view.find('[data-obs-stream-warning-text]').text()).toBe(
      'Added, but not on stream yet. Run the Studio Mode transition.',
    );

    expect(view.find('[data-obs-send-to-stream]').exists()).toBe(true);
  });

  it('names a scene that is not live and offers no button', async () => {
    liveState = 'SceneNotLive';
    const view = await show('SceneNotLive');

    expect(view.find('[data-obs-stream-warning-text]').text()).toContain('scene is not live');
    expect(view.find('[data-obs-send-to-stream]').exists()).toBe(false);
  });

  it('shows nothing when the source is on stream or the state is unknown', async () => {
    expect((await show('OnStream')).find('[data-obs-stream-warning]').exists()).toBe(false);
    mounted?.unmount();
    expect((await show(null)).find('[data-obs-stream-warning]').exists()).toBe(false);
  });

  it('runs the transition only when the button is pressed, then clears the warning', async () => {
    liveState = 'PreviewOnly';
    const view = await show('PreviewOnly');

    expect(posts).toEqual([]);

    await view.find('[data-obs-send-to-stream]').trigger('click');
    await flushPromises();

    expect(posts).toEqual([
      {
        path: '/api/v{version}/channels/{channelId}/obs/overlays/send-to-stream',
        body: { sourceName: 'NomNomzBot - Overlays' },
      },
    ]);

    expect(view.find('[data-obs-stream-warning]').exists()).toBe(false);
  });

  it('keeps the warning while a later read says the source is still off stream', async () => {
    liveState = 'PreviewOnly';
    const view = await show('SceneNotLive');

    expect(view.find('[data-obs-stream-warning]').attributes('data-obs-stream-state')).toBe('PreviewOnly');
  });
});
