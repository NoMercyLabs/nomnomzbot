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

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import SupportersView from '../SupportersView.vue';

// What the stats read answers; null is "no YouTube connection, or the channel hides its count".
let youTubeSubscribers: number | null = null;

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => key === 'dashboard:read',
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/layout/UserName.vue', () => ({
  default: { template: '<span />' },
}));

function answer(path: string) {
  if (path.endsWith('/stats'))
    return { subscriberCount: 12, youTubeSubscribers };

  if (path.endsWith('/members/count'))
    return { count: null };

  return [];
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: answer(path) },
      response: { status: 200, ok: true },
    }),
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  youTubeSubscribers = null;
});

async function tiles(): Promise<string[]> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(SupportersView, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return mounted.findAll('[data-slot="stat-tile"]').map((tile) => tile.text());
}

describe('the YouTube subscribers tile', () => {
  it('shows the subscriber count the stats report, beside the Twitch subscribers', async () => {
    youTubeSubscribers = 3456;

    const shown = await tiles();

    expect(shown.find((tile) => tile.includes('YouTube subscribers'))).toContain('3,456');
    expect(shown.find((tile) => tile.includes('Twitch subscribers'))).toContain('12');
    expect(mounted!.find('[data-slot="stat-strip"]').classes()).toContain('max-sm:grid-cols-2!');
  });

  it('is left out when YouTube gives no number, never shown as 0', async () => {
    const shown = await tiles();

    expect(shown.some((tile) => tile.includes('YouTube subscribers'))).toBe(false);
    expect(shown).toHaveLength(3);
  });
});
