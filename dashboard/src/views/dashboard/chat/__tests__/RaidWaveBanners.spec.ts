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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { RaidWave } from '@/api/raidWaves';
import { i18n } from '@/i18n';

import RaidWaveBanners from '../components/RaidWaveBanners.vue';
import en from '../i18n/en.json';

type Request = { params: { path: { waveId?: string; platformUserId?: string } } };

const server = vi.hoisted(() => ({ waves: [] as RaidWave[] }));

const ok = { status: 200, ok: true } as const;

// Frees accounts as the bot does: a wave without a held account leaves the list.
function release({ waveId, platformUserId }: Request['params']['path']): void {
  server.waves = server.waves
    .map((wave) => ({
      ...wave,
      accounts: wave.accounts.filter((account) =>
        wave.id !== waveId ||
        (platformUserId !== undefined && account.platformUserId !== platformUserId)),
    }))
    .filter((wave) => wave.accounts.length > 0);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async () => ({ data: { data: server.waves }, response: ok }),
    POST: async (_path: string, request: Request) => {
      release(request.params.path);

      return { data: { data: 1 }, response: ok };
    },
  },
}));

function waveOf(watchOnly: boolean): RaidWave {
  return {
    id: 'wave-1',
    provider: 'twitch',
    openedAt: '2026-12-28T20:00:00Z',
    watchOnly,
    accounts: ['1001', '1002'].map((platformUserId) => ({
      platformUserId,
      login: `stranger_${platformUserId}`,
      sample: 'the same long line',
      markedAt: '2026-12-28T20:00:05Z',
    })),
  };
}

let wrapper: VueWrapper | null = null;

// The query library tells the page about new rows on the next timer turn.
async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(): Promise<VueWrapper> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  wrapper = mount(RaidWaveBanners, {
    props: { channelId: 'c1' },
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient }]] },
  });

  await settle();

  return wrapper;
}

beforeEach(() => {
  localStorage.clear();
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
});

describe('the raid wave banner in the chat', () => {
  it('frees one person and keeps holding back the other', async () => {
    server.waves = [waveOf(false)];

    const banners = await open();

    await banners.find('[data-raid-wave-account="1001"] [data-raid-wave-release]').trigger('click');
    await settle();

    expect(banners.find('[data-raid-wave-account="1001"]').exists()).toBe(false);
    expect(banners.find('[data-raid-wave-account="1002"]').exists()).toBe(true);
  });

  it('is gone after "Friendly raid: release all"', async () => {
    server.waves = [waveOf(false)];

    const banners = await open();

    await banners.find('[data-raid-wave-release-all]').trigger('click');
    await settle();

    expect(server.waves).toEqual([]);
    expect(banners.find('[data-raid-wave]').exists()).toBe(false);
  });

  it('offers no release in a watch-only channel, where nobody is held back', async () => {
    server.waves = [waveOf(true)];

    const banners = await open();

    expect(banners.findAll('[data-raid-wave-account]')).toHaveLength(2);
    expect(banners.find('[data-raid-wave-release-all]').exists()).toBe(false);
    expect(banners.find('[data-raid-wave-release]').exists()).toBe(false);
  });
});
