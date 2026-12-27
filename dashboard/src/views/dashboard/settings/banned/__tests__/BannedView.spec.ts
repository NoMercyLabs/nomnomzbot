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
import { DOMWrapper, flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';

import type { ViewerOption } from '@/api/community';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import BannedView from '../BannedView.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Call = {
  method: string;
  path: string;
  userId: string;
  platform?: string;
  reason?: string;
};

const calls = vi.hoisted(() => [] as Call[]);
const access = vi.hoisted(() => ({ unban: true, fails: false }));
const store = vi.hoisted(() => ({
  bans: [] as Record<string, unknown>[],
  viewers: [] as ViewerOption[],
}));

const viewer = (id: string, label: string, platform: string): ViewerOption => ({
  id,
  label,
  subLabel: label.toLowerCase(),
  imageUrl: null,
  inChannel: true,
  platform,
});

const ban = (userId: string, username: string, reason: string | null): Record<string, unknown> => ({
  userId,
  username,
  reason,
  bannedBy: 'Stoney_Eagle',
  bannedAt: '2026-10-01T10:00:00Z',
  platform: 'twitch',
});

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (
      path: string,
      init: { params: { query: {
        search?: string;
        q?: string;
        page: number;
        pageSize: number;
      }; }; },
    ): Promise<Answer> => {
      const { search, q, page, pageSize } = init.params.query;

      if (path.endsWith('/community/search')) {
        return {
          data: { data: store.viewers.filter((row) => row.subLabel.includes(q ?? '')) },
          response: { ok: true, status: 200 },
        };
      }

      const hits = store.bans.filter((row) => String(row.username).includes(search ?? ''));
      const end = page * pageSize;

      return {
        data: {
          data: hits.slice(end - pageSize, end),
          total: hits.length,
          hasMore: end < hits.length,
        },
        response: { ok: true, status: 200 },
      };
    },
    POST: async (
      path: string,
      init: { params: { path: { userId: string } }; body: { reason: string } },
    ): Promise<Answer> => {
      const { userId } = init.params.path;
      const { reason } = init.body;

      calls.push({
        method: 'POST',
        path,
        userId,
        reason,
      });

      store.bans = [ban(userId, `banned-${userId}`, reason), ...store.bans];

      return { response: { ok: true, status: 204 } };
    },
    DELETE: async (
      path: string,
      init: { params: { path: { userId: string }; query: { platform: string } } },
    ): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        userId: init.params.path.userId,
        platform: init.params.query.platform,
      });

      if (access.fails)
        return { error: { detail: 'Twitch said no' }, response: { ok: false, status: 502 } };

      store.bans = store.bans.filter((row) => row.userId !== init.params.path.userId);

      return { response: { ok: true, status: 200 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: computed(() => 'c1'),
    current: computed(() => ({ provider: 'twitch' })),
  }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: (key: string) => key !== 'moderation:unban' || access.unban }),
}));

vi.mock('vue-sonner', () => ({
  toast: { success: vi.fn<() => void>(), error: vi.fn<() => void>() },
}));

let wrapper: VueWrapper | undefined;

async function open(): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  wrapper = mount(BannedView, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return wrapper;
}

// The dialog and the list of people open in a portal, outside the mounted page.
const body = new DOMWrapper(document.body);

async function banBy(typed: string): Promise<void> {
  await body.get('[data-ban-open]').trigger('click');
  await flushPromises();
  await body.get('[data-person-search]').setValue(typed);
  await vi.waitFor(() => expect(body.find('[data-person-option]').exists()).toBe(true));
  await body.get('[data-person-option]').trigger('click');
  await body.get('[data-field="reason"]').setValue('Hate speech');
  await body.get('[data-form-action]').trigger('click');
  await flushPromises();
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  access.unban = true;
  access.fails = false;
  calls.length = 0;
  store.bans = [ban('u1', 'spammer1', 'Spam links'), ban('u2', 'troll2', null)];
  // The Kick person comes first and shares the name: a ban lands on Twitch here, so nobody may be able to pick them.
  store.viewers = [viewer('9009', 'RudeRobin', 'kick'), viewer('3003', 'RudeRobin', 'twitch')];
});

afterEach(() => {
  wrapper?.unmount();
  document.body.innerHTML = '';
  vi.clearAllMocks();
});

describe('BannedView', () => {
  it('lists each banned person with the reason and who banned them', async () => {
    const page = await open();

    expect(page.findAll('[data-ban]').map((row) => row.attributes('data-ban'))).toEqual([
      'twitch:u1',
      'twitch:u2',
    ]);

    expect(page.get('[data-ban="twitch:u1"]').text()).toContain('Spam links');
    expect(page.get('[data-ban="twitch:u1"]').text()).toContain('Banned by Stoney_Eagle');
    expect(page.get('[data-ban="twitch:u2"]').text()).not.toContain('Spam links');
  });

  it('names the platform of each row and says the bot made a ban with no moderator name', async () => {
    store.bans = [
      ban('u1', 'spammer1', 'Spam links'),
      {
        ...ban('UCtroll', 'Troll Tube', null),
        bannedBy: '',
        platform: 'youtube',
      },
    ];

    const page = await open();

    expect(page.get('[data-ban="twitch:u1"]').text()).toContain('Twitch · Spam links');
    expect(page.get('[data-ban="youtube:UCtroll"]').text()).toContain('YouTube · Banned through the bot');
    expect(page.get('[data-ban="youtube:UCtroll"]').text()).not.toContain('Banned by');
  });

  it('keeps two people apart who share a number on Twitch and Kick', async () => {
    store.bans = [ban('55', 'tia', null), { ...ban('55', 'kai', null), platform: 'kick' }];

    const page = await open();

    expect(page.get('[data-ban="twitch:55"]').text()).toContain('tia');
    expect(page.get('[data-ban="kick:55"]').text()).toContain('kai');
  });

  it.each([
    ['the person picked by a part of the name', 'robin', '3003'],
    ['a typed account id that no name finds', '777000', '777000'],
  ])('bans %s, and the ban shows in the list', async (_who, typed, userId) => {
    const page = await open();

    await banBy(typed);

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/channels/{channelId}/community/{userId}/ban',
        userId,
        reason: 'Hate speech',
      },
    ]);

    await vi.waitFor(() => expect(page.find(`[data-ban="twitch:${userId}"]`).exists()).toBe(true));
  });

  it('unbans one person by id and shows the shorter list', async () => {
    const page = await open();

    await page.get('[data-ban-lift="twitch:u1"]').trigger('click');
    await flushPromises();

    expect(calls).toEqual([
      {
        method: 'DELETE',
        path: '/api/v{version}/channels/{channelId}/moderation/bans/{userId}',
        userId: 'u1',
        platform: 'twitch',
      },
    ]);

    expect(page.findAll('[data-ban]').map((row) => row.attributes('data-ban'))).toEqual(['twitch:u2']);
  });

  it('keeps the person on the list when Twitch refuses the unban', async () => {
    access.fails = true;
    const page = await open();

    await page.get('[data-ban-lift="twitch:u1"]').trigger('click');
    await flushPromises();

    expect(calls).toHaveLength(1);
    expect(page.find('[data-ban="twitch:u1"]').exists()).toBe(true);
  });

  it('shows the list without an unban button when the action is not held', async () => {
    access.unban = false;
    const page = await open();

    expect(page.findAll('[data-ban]')).toHaveLength(2);
    expect(page.find('[data-ban-lift]').exists()).toBe(false);
  });

  it('counts every ban, loads the next rows on request and lets the bot search all of them', async () => {
    store.bans = Array.from({ length: 120 }, (_, index) =>
      ban(`u${index}`, `name${index}`, null));

    const page = await open();

    expect(page.text()).toContain('120 people');
    expect(page.findAll('[data-ban]')).toHaveLength(50);

    await page.get('[data-slot="show-more"]').trigger('click');
    await flushPromises();

    expect(page.findAll('[data-ban]')).toHaveLength(100);

    // A person past the loaded rows: only the bot can find them.
    await page.get('[data-slot="search-field"] input').setValue('name119');

    await vi.waitFor(() =>
      expect(page.findAll('[data-ban]').map((row) => row.attributes('data-ban'))).toEqual([
        'twitch:u119',
      ]));
  });

  it('says so when nobody is banned', async () => {
    store.bans = [];
    const page = await open();

    expect(page.text()).toContain('Nobody is banned in your channel.');
  });
});
