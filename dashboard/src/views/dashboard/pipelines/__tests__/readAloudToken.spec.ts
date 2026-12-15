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
import { createMemoryHistory, createRouter } from 'vue-router';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import { i18n } from '@/i18n';

import StepField from '../components/StepField.vue';
import { settingRows } from '../components/stepFields';
import en from '../i18n/en.json';

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (): boolean =>
      false,
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('channel-1') }),
}));

const descriptor = {
  type: 'play_tts',
  fields: [{
    name: 'text',
    kind: 'text',
    required: false,
    repeatable: false,
    description: null,
    templated: true,
    declaresVariable: false,
  }],
} as unknown as PipelineActionDescriptor;

const words = {
  t: (key: string): string =>
    i18n.global.t(key),
  te: (key: string): boolean =>
    i18n.global.te(key),
  text: (): string =>
    '',
};

let mounted: VueWrapper | null = null;

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);

  globalThis.fetch = (async () =>
    new Response(JSON.stringify({ data: [] }), { status: 200 })) as typeof fetch;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function mountText(saved: string): Promise<VueWrapper> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{
      path: '/',
      component: { template: '<div />' },
    }],
  });
  const [row] = settingRows('play_tts', { text: saved }, descriptor, words);

  mounted = mount(StepField, {
    attachTo: document.body,
    props: { row: row! },
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  await flushPromises();

  return mounted;
}

describe('the read-aloud text field', () => {
  it('offers {input} as "Viewer\'s message" and keeps the saved value as the token', async () => {
    const form = await mountText('{input}');
    const chip = document.body.querySelector<HTMLElement>('[data-token="{input}"]');

    expect(chip?.textContent?.trim()).toBe('Viewer\'s message');
    expect(document.body.querySelector('textarea')?.value).toBe('{input}');
    expect(form.emitted('change')).toBeUndefined();
  });

  it('adds the token itself, not its label, when the chip is chosen', async () => {
    const form = await mountText('Hello');

    document.body.querySelector<HTMLElement>('[data-token="{input}"]')!.click();
    await flushPromises();

    expect(form.emitted('change')).toEqual([['Hello {input}']]);
  });
});
