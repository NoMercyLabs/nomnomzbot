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
import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h } from 'vue';
import { RouterLink, createMemoryHistory, createRouter } from 'vue-router';

import { chatKey } from '@/api/chat';
import { memberKey } from '@/api/community';
import { activityKey, homeStatsKey } from '@/api/home';
import { communityListKey, userNotesKey, viewerProfileKey } from '@/api/people';
import { prefetchRouteData } from '@/api/prefetch';
import { lookup } from '@/lib/array';
import { personOn } from '@/lib/person';

import { useIntentPrefetch } from '../useIntentPrefetch';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
}));

vi.mock('@/api/client', () => ({ client: http }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

const ok = { ok: true, status: 200 } as const satisfies Answer['response'];
const settle = (): Promise<void> => new Promise((done) => setTimeout(done, 0));

const answers = {
  '/api/v{version}/channels/{channelId}/chat/messages': [{ id: 'm1', timestamp: '2026-10-16T10:00:00Z' }],
  '/api/v{version}/channels/{channelId}/chat/emotes': [{ id: 'e1' }],
  '/api/v{version}/channels/{channelId}/community': [{ id: '42' }],
  '/api/v{version}/channels/{channelId}/community/{userId}': {
    id: '42',
    username: 'viewer',
    internalUserId: 'g-42',
  },
  '/api/v{version}/channels/{channelId}/community/{userId}/profile': { id: 'g-42' },
  '/api/v{version}/channels/{channelId}/moderation/users/{userId}/notes': [{ id: 1 }],
  '/api/v{version}/dashboard/{channelId}/stats': { viewers: 3 },
  '/api/v{version}/dashboard/{channelId}/activity': [],
} as const satisfies Record<string, unknown>;

const stub = defineComponent({ render: () => h('div') });
const lazyChat = vi.fn<() => Promise<typeof stub>>(() => Promise.resolve(stub));

let queries: QueryClient;
let wrapper: VueWrapper;

async function mountFrame(): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app',
        name: 'dashboard-home',
        component: stub,
      },
      {
        path: '/app/chat',
        name: 'dashboard-chat',
        component: lazyChat,
      },
      {
        path: '/app/people',
        name: 'dashboard-people',
        component: stub,
      },
    ],
  });

  await router.push('/app');
  await router.isReady();

  const Host = defineComponent({
    setup() {
      useIntentPrefetch();

      return () => h('div', [
        h(RouterLink, { to: { name: 'dashboard-chat' } }, () => 'Chat'),
        h(RouterLink, { to: { name: 'dashboard-people' } }, () => 'People'),
        h('button', { 'data-user': '42' }, 'viewer'),
        h('button', { 'data-user': '42', 'data-user-platform': 'kick' }, 'viewer'),
        h('a', { href: 'https://example.com/x' }, 'outside'),
      ]);
    },
  });

  wrapper = mount(Host, {
    attachTo: document.body,
    global: { plugins: [router, [VueQueryPlugin, { queryClient: queries }]] },
  });
}

function point(selector: string, type: string = 'pointerover'): void {
  wrapper.find(selector).element.dispatchEvent(new MouseEvent(type, { bubbles: true }));
}

describe('useIntentPrefetch', () => {
  beforeEach(async () => {
    vi.clearAllMocks();

    http.GET.mockImplementation((path: string) =>
      Promise.resolve({
        data: { data: lookup(answers, path) },
        response: ok,
      }));

    queries = new QueryClient();
    await mountFrame();
  });

  afterEach(() => {
    wrapper.unmount();
  });

  it('puts the chat history and emotes in the cache when the pointer reaches the chat link', async () => {
    expect(queries.getQueryData(chatKey('c1'))).toBeUndefined();

    point('a[href="/app/chat"]');
    await settle();

    const history = queries.getQueryData<Array<{ id: string }>>(chatKey('c1'));

    expect(history?.map((line) => line.id)).toEqual(['m1']);
    expect(queries.getQueryData([...chatKey('c1'), 'emotes'])).toEqual([{ id: 'e1' }]);
  });

  it('loads the code chunk of the page the link opens', async () => {
    point('a[href="/app/chat"]');
    await settle();

    expect(lazyChat).toHaveBeenCalledTimes(1);
  });

  it('reacts to focus and touch the same way as to the pointer', async () => {
    point('a[href="/app/people"]', 'focusin');
    await settle();

    expect(queries.getQueryData(communityListKey('c1', 'all', ''))).toBeDefined();

    queries.clear();
    point('a[href="/app/chat"]', 'touchstart');
    await settle();

    expect(queries.getQueryData(chatKey('c1'))).toBeDefined();
  });

  it('puts the member, the viewer profile and the notes in the cache when the pointer reaches a name', async () => {
    point('button[data-user="42"]');
    await settle();

    const person = personOn('twitch', '42');
    const member = queries.getQueryData<{ username: string }>(memberKey('c1', person));

    expect(member?.username).toBe('viewer');
    expect(queries.getQueryData(viewerProfileKey('c1', 'g-42'))).toEqual({ id: 'g-42' });
    expect(queries.getQueryData(userNotesKey('c1', person))).toEqual([{ id: 1 }]);
  });

  it('asks for the Kick person when the name is a Kick name, and leaves the Twitch person alone', async () => {
    point('button[data-user-platform="kick"]');
    await settle();

    const kickPerson = personOn('kick', '42');
    const twitchPerson = personOn('twitch', '42');
    const member = queries.getQueryData<{ username: string }>(memberKey('c1', kickPerson));

    expect(member?.username).toBe('viewer');
    expect(queries.getQueryData(memberKey('c1', twitchPerson))).toBeUndefined();
    expect(queries.getQueryData(userNotesKey('c1', twitchPerson))).toBeUndefined();
  });

  it('does not ask again for an entry that is still fresh', async () => {
    point('a[href="/app/chat"]');
    await settle();

    const before = http.GET.mock.calls.length;

    point('a[href="/app/chat"]');
    await settle();

    expect(http.GET.mock.calls.length).toBe(before);
  });

  it('ignores a link that leaves the app', async () => {
    point('a[href="https://example.com/x"]');
    await settle();

    expect(http.GET).not.toHaveBeenCalled();
  });

  it('warms the home page with its reads', async () => {
    await prefetchRouteData(queries, 'dashboard-home', 'c1');

    expect(queries.getQueryData(homeStatsKey('c1'))).toEqual({ viewers: 3 });
    expect(queries.getQueryData(activityKey('c1'))).toEqual([]);
  });
});
