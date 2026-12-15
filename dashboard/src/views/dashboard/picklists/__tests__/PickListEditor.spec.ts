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

import type { PickList } from '@/api/pickLists';
import { i18n } from '@/i18n';
import common from '@/i18n/locales/en.json';

import PickListEditor from '../PickListEditor.vue';
import en from '../i18n/en.json';

type PutInit = { body: Record<string, unknown>; params: { path: { id: string } } };

const puts: PutInit[] = [];
const refusal = vi.hoisted(() => ({ reason: null as string | null }));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    PUT: async (_path: string, init: PutInit) => {
      puts.push(init);

      if (refusal.reason !== null) {
        return {
          error: { detail: refusal.reason },
          response: { status: 409, ok: false },
        };
      }

      return { data: {}, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: () => true }),
}));

const list: PickList = {
  id: 'a',
  name: 'jokes',
  description: 'Dad jokes',
  items: ['one', 'two'],
  createdAt: '2026-10-01T12:00:00Z',
  updatedAt: '2026-10-01T12:00:00Z',
} as PickList;

let mounted: VueWrapper | null = null;

beforeEach(() => {
  puts.length = 0;
  refusal.reason = null;
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', common);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

async function openRename(newName: string): Promise<void> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(PickListEditor, {
    props: { list },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await mounted.get('[data-rename-open]').trigger('click');
  await mounted.get('[data-rename-input]').setValue(newName);
  await mounted.get('[data-rename] form').trigger('submit');
  await flushPromises();
}

describe('PickListEditor rename', () => {
  it('sends the PUT for the same id with the new name and the saved description and items', async () => {
    await openRename('dad jokes');

    expect(puts).toHaveLength(1);
    expect(puts[0]?.params.path.id).toBe('a');

    expect(puts[0]?.body).toEqual({
      name: 'dad-jokes',
      description: 'Dad jokes',
      items: ['one', 'two'],
    });

    expect(mounted?.find('[data-rename-input]').exists()).toBe(false);
  });

  it('keeps the field open and shows the server reason when the rename is refused', async () => {
    refusal.reason = 'A random response with that name already exists.';
    await openRename('greetings');

    expect(puts).toHaveLength(1);
    expect(mounted?.find('[data-rename-input]').exists()).toBe(true);
    expect(mounted?.text()).toContain('A random response with that name already exists.');
  });
});
