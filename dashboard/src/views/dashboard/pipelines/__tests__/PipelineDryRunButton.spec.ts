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
import { createPinia, setActivePinia, type Pinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import PipelineDryRunButton from '../components/PipelineDryRunButton.vue';
import en from '../i18n/en.json';

type Post = { path: string; body: Record<string, unknown> | undefined };

const posts: Post[] = [];
let held: string[] = ['pipelines:write'];
let pinia: Pinia;
let mounted: VueWrapper | null = null;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: path.endsWith('/roles/effective/me')
        ? { heldActionKeys: held }
        : [] },
      response: { status: 200, ok: true },
    }),
    POST: async (path: string, options?: { body?: Record<string, unknown> }) => {
      posts.push({ path, body: options?.body });

      return {
        data: {
          data: {
            success: true,
            durationMs: 12,
            hostCallCount: 0,
            capturedEffects: [],
            chatOutput: ['Welcome, tester!'],
            log: [],
            trace: [{
              stepId: 's1',
              stepType: 'send_message',
              output: 'Welcome, tester!',
            }],
          },
        },
        response: { status: 200, ok: true },
      };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

beforeEach(() => {
  posts.length = 0;
  held = ['pipelines:write'];
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(PipelineDryRunButton, {
    attachTo: document.body,
    props: { pipelineId: 'p1', name: 'hello' },
    global: { plugins: [i18n, pinia, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

const button = (): HTMLButtonElement | null =>
  document.body.querySelector<HTMLButtonElement>('[data-pipeline-dry-run]');

describe('Pipeline dry-run button', () => {
  it('dry-runs the pipeline and shows what the bot would say and what each step did', async () => {
    await open();
    button()!.click();
    await flushPromises();
    await new Promise((done) => setTimeout(done, 0));
    await flushPromises();

    expect(posts).toHaveLength(1);
    expect(posts[0]!.path).toContain('/pipelines/{id}/test-run');
    expect(posts[0]!.body).toMatchObject({ mode: 'dry' });

    const result = document.body.querySelector('[data-pipeline-dry-run-result]')!;

    expect(result.textContent).toContain('The test passed in 12 ms.');
    expect(result.textContent).toContain('Welcome, tester!');
    expect(result.querySelectorAll('[data-dry-run-step]')).toHaveLength(1);
  });

  it('is absent for a person without pipelines:write', async () => {
    held = [];
    await open();

    expect(button()).toBeNull();
  });
});
