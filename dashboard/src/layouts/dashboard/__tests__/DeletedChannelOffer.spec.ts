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
import { computed, defineComponent, h, ref } from 'vue';

import { accountsToReconnect } from '@/composables/accountsToReconnect';
import { useRestoreOffer } from '@/composables/useRestoreOffer';
import { i18n } from '@/i18n';

import DeletedChannelOffer from '../DeletedChannelOffer.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Row = {
  id: string;
  displayName: string;
  permanentAfter: string;
};

const mine = {
  id: 'c1',
  displayName: 'Stoney_Eagle',
  permanentAfter: '2026-12-30T10:00:00Z',
} as const satisfies Row;
const bot = {
  rows: [] as Row[],
  listFails: false,
  refuses: false,
  restored: [] as string[],
};
const lists = {
  channels: ref<{ kind: string }[]>([]),
  isLoaded: ref(true),
};

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (): Promise<Answer> =>
      bot.listFails
        ? { error: {}, response: { status: 500, ok: false } }
        : { data: { data: bot.rows }, response: { status: 200, ok: true } },
    POST: async (
      _path: string,
      options: { params: { path: { channelId: string } } },
    ): Promise<Answer> => {
      if (bot.refuses)
        return { error: {}, response: { status: 403, ok: false } };

      const { channelId } = options.params.path;

      bot.restored.push(channelId);
      bot.rows = bot.rows.filter((row) => row.id !== channelId);

      return {
        data: { data: { accountsToReconnect: ['twitch', 'spotify'] } },
        response: { status: 200, ok: true },
      };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channels: computed(() => lists.channels.value),
    channelId: ref(null),
    isLoaded: lists.isLoaded,
  }),
}));

const Frame = defineComponent({
  setup() {
    const offer = useRestoreOffer();

    return () =>
      offer.isOpen.value
        ? h(DeletedChannelOffer, { offer })
        : h('p', 'the page');
  },
});

let frame: VueWrapper;

async function open(): Promise<void> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  frame = mount(Frame, { global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] } });
  await flushPromises();
}

beforeEach(() => {
  bot.rows = [mine];
  bot.listFails = false;
  bot.refuses = false;
  bot.restored = [];
  lists.channels.value = [];
  lists.isLoaded.value = true;
  accountsToReconnect.value = [];
});

afterEach(() => {
  frame.unmount();
});

describe('the restore offer after a sign-in', () => {
  it('names the deleted channel and its last day, and restores nothing by itself', async () => {
    await open();

    const row = frame.get('[data-slot="deleted-channel"]');

    expect(row.text()).toContain('Stoney_Eagle');
    expect(row.text()).toContain('2026');
    expect(bot.restored).toEqual([]);
  });

  it('brings the channel back, leaves, and keeps the accounts to connect again', async () => {
    await open();
    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(bot.restored).toEqual(['c1']);
    expect(frame.text()).toBe('the page');
    expect(accountsToReconnect.value).toEqual(['twitch', 'spotify']);
  });

  it('shows a refused restore as an error and keeps the offer', async () => {
    bot.refuses = true;
    await open();
    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(frame.get('[role="alert"]').text()).not.toBe('');
    expect(frame.find('[data-slot="deleted-channel"]').exists()).toBe(true);
    expect(accountsToReconnect.value).toEqual([]);
  });

  it('says the check failed and tries again on request', async () => {
    bot.listFails = true;
    await open();

    expect(frame.get('[role="alert"]').text()).not.toBe('');

    bot.listFails = false;
    await frame.get('[data-retry]').trigger('click');
    await flushPromises();

    expect(frame.get('[data-slot="deleted-channel"]').text()).toContain('Stoney_Eagle');
  });

  it.each([
    ['the person has a channel', () => { lists.channels.value = [{ kind: 'own' }]; }],
    ['the channel lists are still loading', () => { lists.isLoaded.value = false; }],
    ['nothing is deleted', () => { bot.rows = []; }],
  ])('stays away while %s', async (_, arrange) => {
    arrange();
    await open();

    expect(frame.text()).toBe('the page');
  });

  it('is there for a person who only moderates other channels', async () => {
    lists.channels.value = [{ kind: 'moderated' }];
    await open();

    expect(frame.find('[data-slot="deleted-channel"]').exists()).toBe(true);
  });
});
