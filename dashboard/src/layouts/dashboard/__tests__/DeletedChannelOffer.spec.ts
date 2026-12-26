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

import { restoredChannel } from '@/composables/restoredChannel';
import type { PaidPlanEnd } from '@/composables/usePaidPlanText';
import { useRestoreOffer } from '@/composables/useRestoreOffer';
import { i18n } from '@/i18n';

import DeletedChannelOffer from '../DeletedChannelOffer.vue';
import DeletedChannelRows from '../DeletedChannelRows.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Refusal = {
  status: number;
  code?: string;
  message?: string;
};
type Row = {
  id: string;
  displayName: string;
  permanentAfter: string;
  paidPlan?: PaidPlanEnd;
};

const mine = {
  id: 'c1',
  displayName: 'Stoney_Eagle',
  permanentAfter: '2026-12-30T10:00:00Z',
} as const satisfies Row;
const endingPlan = {
  name: 'Pro',
  state: 'ending',
  endsAt: '2027-01-15T12:00:00Z',
} as const satisfies PaidPlanEnd;
const bot = {
  rows: [] as Row[],
  listFails: false,
  refusal: null as Refusal | null,
  restored: [] as string[],
};
const lists = {
  channels: ref<{ kind: string }[]>([]),
  isLoaded: ref(true),
  isAboveAPage: false,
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
      if (bot.refusal)
        return { error: bot.refusal, response: { status: bot.refusal.status, ok: false } };

      const { channelId } = options.params.path;

      const paidPlan = bot.rows.find((row) => row.id === channelId)?.paidPlan;

      bot.restored.push(channelId);
      bot.rows = bot.rows.filter((row) => row.id !== channelId);

      return {
        data: { data: { accountsToReconnect: ['twitch', 'spotify'], paidPlan } },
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
    const view = lists.isAboveAPage
      ? DeletedChannelRows
      : DeletedChannelOffer;

    return () =>
      offer.isOpen.value
        ? h(view, { offer })
        : h('p', { 'data-nothing-left': String(offer.isNothingLeft.value) }, 'the page');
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
  bot.refusal = null;
  bot.restored = [];
  lists.channels.value = [];
  lists.isLoaded.value = true;
  lists.isAboveAPage = false;
  restoredChannel.value = null;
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

  it.each([
    ['the primary button of its own page', false, 'default'],
    ['no primary button above a page that has its own', true, 'outline'],
  ])('is %s', async (_, isAboveAPage, variant) => {
    lists.isAboveAPage = isAboveAPage;
    await open();

    expect(frame.get('[data-restore]').attributes('data-variant')).toBe(variant);
  });

  it('brings the channel back, leaves, and keeps the accounts to connect again', async () => {
    await open();
    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(bot.restored).toEqual(['c1']);
    expect(frame.text()).toBe('the page');
    expect(restoredChannel.value?.accountsToReconnect).toEqual(['twitch', 'spotify']);
  });

  it('says what happens to the paid plan, and keeps it for the notice after the restore', async () => {
    bot.rows = [{ ...mine, paidPlan: endingPlan }];
    await open();

    expect(frame.get('[data-paid-plan]').text()).toContain('The Pro plan ends on Jan\u00A015,\u00A02027.');

    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(restoredChannel.value?.paidPlan).toEqual(endingPlan);
  });

  it('shows a refused restore as an error and keeps the offer', async () => {
    bot.refusal = { status: 403 };
    await open();
    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(frame.get('[role="alert"]').text()).not.toBe('');
    expect(frame.find('[data-slot="deleted-channel"]').exists()).toBe(true);
    expect(restoredChannel.value).toBeNull();
  });

  it('says in plain words that the time to restore is over', async () => {
    bot.refusal = {
      status: 409,
      code: 'CHANNEL_RESTORE_WINDOW_EXPIRED',
      message: 'This channel can no longer be restored.',
    };

    await open();
    await frame.get('[data-restore]').trigger('click');
    await flushPromises();

    expect(frame.get('[role="alert"]').text())
      .toBe('The time to bring this channel back is over. It is gone for good.');
  });

  it('says the check failed and tries again on request', async () => {
    bot.listFails = true;
    await open();

    expect(frame.text()).toContain('could not be loaded');
    expect(frame.text()).not.toContain('You deleted your channel');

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

  it.each([
    ['true once the bot says nothing is left to restore', () => { bot.rows = []; }, 'true'],
    ['false for a person with a channel', () => { lists.channels.value = [{ kind: 'own' }]; }, 'false'],
    ['false while the lists load', () => { lists.isLoaded.value = false; }, 'false'],
  ])('answers whether nothing is left: %s', async (_, arrange, expected) => {
    arrange();
    await open();

    expect(frame.get('p').attributes('data-nothing-left')).toBe(expected);
  });

  it('is there for a person who only moderates other channels', async () => {
    lists.channels.value = [{ kind: 'moderated' }];
    await open();

    expect(frame.find('[data-slot="deleted-channel"]').exists()).toBe(true);
  });
});
