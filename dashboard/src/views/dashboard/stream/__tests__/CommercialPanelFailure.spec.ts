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

import { VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import CommercialPanel from '../CommercialPanel.vue';
import en from '../i18n/en.json';

const toasts = vi.hoisted(() => ({ errors: [] as string[] }));

vi.mock('@/composables/useActionToast', () => ({
  toastError: (message: string): void => {
    toasts.errors.push(message);
  },
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    POST: async () => ({
      error: { status: 400, detail: 'Twitch only allows an ad break while you are live.' },
      response: { status: 400, ok: false },
    }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (): boolean => true,
  }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  toasts.errors.length = 0;
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('the commercial panel when the server refuses', () => {
  it('says that the ad break failed, with the reason, in one message', async () => {
    mounted = mount(CommercialPanel, {
      attachTo: document.body,
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
    });

    document.body.querySelector<HTMLButtonElement>('[data-commercial-run]')?.click();
    await flushPromises();

    // The default message waits one macrotask so a catch clause can claim the error first.
    await new Promise<void>((resolve) => {
      setTimeout(resolve, 0);
    });

    expect(toasts.errors).toHaveLength(1);
    expect(toasts.errors[0]).toContain('Twitch only allows an ad break while you are live.');
  });
});
