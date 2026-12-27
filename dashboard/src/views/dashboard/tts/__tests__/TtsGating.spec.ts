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
import { ref, type Component } from 'vue';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import PlaySampleButton from '../PlaySampleButton.vue';
import TtsRewardsPanel from '../TtsRewardsPanel.vue';

const held = vi.hoisted(() => ({ keys: [] as string[] }));

const reward = {
  id: 'r1',
  title: 'Say it out loud',
  cost: 500,
  speaksViaTts: false,
};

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
    GET: async (path: string) => ({
      data: {
        data: path.endsWith('/rewards')
          ? [reward]
          : null,
      },
      response: { status: 200, ok: true },
    }),
  },
}));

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

async function open(
  component: Component,
  keys: string[],
  props: Record<string, unknown> = {},
): Promise<VueWrapper> {
  held.keys = keys;

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(component, {
    attachTo: document.body,
    props,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return mounted;
}

describe('TTS shows only what the person may use', () => {
  it('switches the voice sample button off without tts:voice:test and lets the tester press it', async () => {
    const without = await open(PlaySampleButton, [], { voiceId: 'v1' });

    expect(without.get('[data-voice-play]').attributes('aria-disabled')).toBe('true');

    without.unmount();
    mounted = null;

    const tester = await open(PlaySampleButton, ['tts:voice:test'], { voiceId: 'v1' });

    expect(tester.get('[data-voice-play]').attributes('aria-disabled')).toBe('false');
  });

  // The bot saves this switch under reward:manage; a Moderator holds only tts:config:write.
  it('switches the reward switches off for a Moderator and on for who manages rewards', async () => {
    const moderator = await open(TtsRewardsPanel, ['tts:config:write']);

    expect(moderator.get('[role="switch"]').attributes('disabled')).toBeDefined();

    moderator.unmount();
    mounted = null;

    const manager = await open(TtsRewardsPanel, ['reward:manage']);

    expect(manager.get('[role="switch"]').attributes('disabled')).toBeUndefined();
  });
});
