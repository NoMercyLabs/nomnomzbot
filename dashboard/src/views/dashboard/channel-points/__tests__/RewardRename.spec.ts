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
import { defineComponent, h, ref } from 'vue';

import type { Reward } from '@/api/rewards';
import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';

import RewardEditor from '../components/RewardEditor.vue';
import { TITLE_MAX } from '../components/rewardLimits';
import en from '../i18n/en.json';

type Patch = { rewardId: unknown; body: Record<string, unknown> };
type PatchOptions = { params?: { path?: { rewardId?: string } }; body?: Record<string, unknown> };

const patches: Patch[] = [];

const reward = {
  id: 'r1',
  title: 'Hydrate',
  prompt: '',
  cost: 500,
  backgroundColor: '#ff0066',
  isEnabled: true,
  isPaused: false,
  isManageable: true,
  isUserInputRequired: false,
  autoAccept: false,
  response: '',
} as unknown as Reward;

const ok = (data: unknown): { data: { data: unknown }; response: { status: number } } => ({
  data: { data },
  response: { status: 200 },
});

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      if (path.endsWith('/roles/effective/me'))
        return ok({ heldActionKeys: ['reward:read', 'reward:manage'] });

      return ok([reward]);
    },
    PATCH: async (_path: string, options?: PatchOptions) => {
      patches.push({ rewardId: options?.params?.path?.rewardId, body: options?.body ?? {} });

      return { response: { status: 200 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

async function open(): Promise<VueWrapper> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  const framed = defineComponent(() => () => h(TooltipProvider, () =>
    h(RewardEditor, { reward, switchable: true })));

  mounted = mount(framed, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return mounted;
}

async function renameTo(view: VueWrapper, name: string): Promise<void> {
  await view.get('[data-rename-open]').trigger('click');
  await view.get('[data-rename-input]').setValue(name);
  await view.get('[data-rename] form').trigger('submit');
  await flushPromises();
}

beforeEach(() => {
  patches.length = 0;
  localStorage.clear();
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('RewardEditor rename', () => {
  it('sends the new title alone', async () => {
    const view = await open();

    await renameTo(view, 'Drink water');

    expect(patches).toEqual([{ rewardId: 'r1', body: { title: 'Drink water' } }]);
  });

  it('keeps an over-long title unsent and says why', async () => {
    const view = await open();

    await renameTo(view, 'x'.repeat(TITLE_MAX + 1));

    expect(patches).toEqual([]);
    expect(view.text()).toContain(`${TITLE_MAX} characters`);
  });

  it('is not undone by saving other edits that were open', async () => {
    const view = await open();

    await view.get('[data-field="cost"]').setValue('750');
    await renameTo(view, 'Drink water');

    const save = view.findAll('button')
      .find((button) => button.text() === i18n.global.t('resourceEditor.save'));

    await save?.trigger('click');
    await flushPromises();

    expect(patches).toHaveLength(2);
    expect(patches[1]?.body).toMatchObject({ title: 'Drink water', cost: 750 });
  });

  it('keeps an empty title unsent', async () => {
    const view = await open();

    await view.get('[data-rename-open]').trigger('click');
    await view.get('[data-rename-input]').setValue('   ');

    expect(view.get('[data-rename-save]').attributes('disabled')).toBeDefined();
    expect(patches).toEqual([]);
  });
});
