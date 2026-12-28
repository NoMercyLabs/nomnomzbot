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
import { defineComponent, h, ref } from 'vue';

import { i18n } from '@/i18n';

import BudgetPanel from '../BudgetPanel.vue';
import en from '../i18n/en.json';
import KeysPanel from '../KeysPanel.vue';

type Sent = {
  method: string;
  body: unknown;
};

const sent: Sent[] = [];
let readFails = false;
let used = 0;

const config = () =>
  ({
    defaultVoiceId: null,
    hasAzureByokKey: true,
    hasElevenLabsByokKey: false,
    azureRegion: 'westeurope',
    providerBudgets: [
      {
        provider: 'azure',
        monthlyCharacters: 1000,
        used,
        remaining: 1000 - used,
        shares: [],
      },
    ],
    fallbackProviders: [],
  }) as const satisfies Record<string, unknown>;

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => {
      if (readFails && path.endsWith('/tts/config'))
        return { data: undefined, response: { status: 429, ok: false } };

      const body = path.endsWith('/tts/config')
        ? config()
        : null;

      return { data: { data: body }, response: { status: 200, ok: true } };
    },
    PUT: async (_path: string, init?: { body?: unknown }): Promise<unknown> => {
      sent.push({ method: 'PUT', body: init?.body });

      return { response: { status: 200, ok: true } };
    },
    DELETE: async (): Promise<unknown> => {
      sent.push({ method: 'DELETE', body: undefined });

      return { response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let queries: QueryClient;
let pinia: Pinia;

beforeEach(() => {
  sent.length = 0;
  readFails = false;
  used = 0;
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(): Promise<void> {
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  const page = defineComponent({ render: () => [h(KeysPanel), h(BudgetPanel)] });

  mounted = mount(page, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const element = <Found extends HTMLElement>(selector: string): Found | null =>
  document.body.querySelector<Found>(selector);

describe('TTS keys and budgets', () => {
  it('claims no missing key and offers no budget save when the settings cannot be read', async () => {
    readFails = true;
    await open();

    expect(element('[data-key-form="azure"]')).toBeNull();
    expect(element('[form="tts-budget-form"]')).toBeNull();
  });

  it('keeps a typed budget through a later read and saves it', async () => {
    await open();

    const box = element<HTMLInputElement>('#budget-azure') as HTMLInputElement;

    box.value = '5000';
    box.dispatchEvent(new Event('input'));
    used = 40;
    await queries.invalidateQueries();
    await settle();

    expect(box.value).toBe('5000');

    element<HTMLButtonElement>('[form="tts-budget-form"]')?.click();
    await settle();

    expect(sent[0]?.body).toEqual({
      providerBudgets: [{
        provider: 'azure',
        monthlyCharacters: 5000,
        shares: [],
      }],
      fallbackProviders: [],
    });
  });

  it('removes a stored key only after the person confirms', async () => {
    await open();

    element<HTMLButtonElement>('[data-key-remove="azure"]')?.click();
    await settle();

    expect(sent).toEqual([]);

    element<HTMLButtonElement>('[data-confirm-action]')?.click();
    await settle();

    expect(sent).toEqual([{ method: 'DELETE', body: undefined }]);
  });
});
