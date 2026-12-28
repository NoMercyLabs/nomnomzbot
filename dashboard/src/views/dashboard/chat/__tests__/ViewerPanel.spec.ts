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
import { h } from 'vue';

import {
  BackHost,
  expectStepAdded,
  expectStepPopped,
  position,
  pressBack,
  settle,
  startHistory,
} from '@/__tests__/backHistory';
import type { ChatLine } from '@/api/chat';
import { i18n } from '@/i18n';
import { personOn } from '@/lib/person';
import { clockHours } from '@/lib/time';

import en from '../i18n/en.json';
import ViewerPanel from '../components/ViewerPanel.vue';

type Options = { body?: unknown };
type Call = {
  method: string;
  path: string;
  body: unknown;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let actionOk: boolean = true;
// Who is signed in, and whose channel this is.
let signedInAs: string = 'kitte';
let channelLogin: string = 'kitte';

const member = {
  id: 'u1',
  internalUserId: 'g1',
  username: 'dukasoft',
  displayName: 'DukaSoft',
  profileImageUrl: null,
  messageCount: 2811,
  watchHours: 42,
  commandsUsed: 9,
  trustLevel: 'viewer',
  isBanned: false,
  firstSeen: '2026-01-01T00:00:00Z',
  lastSeen: '2026-10-12T18:00:00Z',
  recentActivity: [],
  banHistory: [],
  isVip: null as boolean | null,
  isModerator: null as boolean | null,
};

const profile = {
  identity: {
    userId: 'g1',
    username: 'dukasoft',
    displayName: 'DukaSoft',
    accountCreatedAtUtc: '2015-03-01T00:00:00Z',
  },
  economy: {
    wallet: {
      balance: 6022,
      lifetimeEarned: 6627,
      lifetimeSpent: 605,
    },
  },
};

const currency = {
  currencyName: 'feather',
  currencyNamePlural: 'feathers',
  isEnabled: true,
};

function bodyFor(path: string): unknown {
  if (path.endsWith('/auth/me'))
    return { username: signedInAs };

  if (path.endsWith('/economy/config'))
    return currency;

  if (path.endsWith('/profile'))
    return profile;

  if (path.endsWith('/relay-accounts'))
    return [];

  return member;
}

vi.mock('@/api/access', () => ({ useChannelAccess: () => ({ can: () => true }) }));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      const body = bodyFor(path);

      return { data: { data: body }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      return actionOk
        ? { data: { data: null }, response: { status: 200, ok: true } }
        : { error: {}, response: { status: 500, ok: false } };
    },
    // The relay write answers with the list the bot now holds.
    PUT: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'PUT',
        path,
        body: options?.body,
      });

      const { isRelay, ...account } = (options?.body ?? { isRelay: false }) as { isRelay: boolean };

      return actionOk
        ? { data: { data: isRelay
            ? [account]
            : [] }, response: { status: 200, ok: true } }
        : { error: {}, response: { status: 500, ok: false } };
    },
  },
}));

const line = (id: string, userId: string, name: string, message: string, at: string): ChatLine =>
  ({
    id,
    channelId: 'c1',
    userId,
    displayName: name,
    username: name.toLowerCase(),
    message,
    fragments: [{ type: 'text', text: message }],
    color: '#ff69b4',
    timestamp: at,
    provider: 'twitch',
  }) as unknown as ChatLine;

const feed: ChatLine[] = [
  line('m1', 'u1', 'DukaSoft', 'first', '2026-10-12T18:01:00Z'),
  line('m2', 'u2', 'Bob', 'not theirs', '2026-10-12T18:02:00Z'),
  line('m3', 'u1', 'DukaSoft', 'second', '2026-10-12T18:03:00Z'),
  line('m4', 'u1', 'DukaSoft', 'third', '2026-10-12T18:04:00Z'),
  line('m5', 'u1', 'DukaSoft', 'fourth', '2026-10-12T18:05:00Z'),
  line('m6', 'u1', 'DukaSoft', 'fifth', '2026-10-12T18:06:00Z'),
  line('m7', 'u1', 'DukaSoft', 'sixth', '2026-10-12T18:07:00Z'),
  line('m8', 'u1', 'DukaSoft', 'seventh', '2026-10-12T18:08:00Z'),
];

let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;
  actionOk = true;
  signedInAs = 'kitte';
  channelLogin = 'kitte';
  member.isModerator = null;
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function show(
  userId: string | null,
  hour12 = false,
  lines: ChatLine[] = feed,
): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  clockHours.value = hour12
    ? '12'
    : '24';

  mounted = mount(ViewerPanel, {
    attachTo: document.body,
    props: {
      chatter: userId === null
        ? null
        : personOn('twitch', userId),
      channelId: 'c1',
      channelLogin,
      channelPlatform: 'twitch',
      lines,
    },
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return mounted;
}

const text = (): string => document.body.textContent ?? '';
const button = (name: string): HTMLElement | undefined =>
  [...document.body.querySelectorAll<HTMLElement>('button')].find(
    (item) => item.textContent?.trim() === name,
  );

async function press(name: string): Promise<void> {
  button(name)?.click();
  await flushPromises();
}

const posts = (): Call[] =>
  calls.filter((call) => call.method === 'POST');

describe('ViewerPanel', () => {
  it('marks the viewer as a relay account on their own platform and shows the switch on', async () => {
    await show('u1');
    const relaySwitch = (): HTMLElement =>
      document.body.querySelector<HTMLElement>('[data-viewer-relay] [role="switch"]')!;

    expect(text()).toContain(en.dashboard.chat.viewer.relay);
    expect(relaySwitch().getAttribute('aria-checked')).toBe('false');

    relaySwitch().click();
    await flushPromises();

    expect(calls.filter((call) => call.method === 'PUT')).toEqual([
      {
        method: 'PUT',
        path: '/api/v{version}/channels/{channelId}/chat/relay-accounts',
        body: {
          provider: 'twitch',
          userId: 'u1',
          displayName: 'DukaSoft',
          isRelay: true,
        },
      },
    ]);

    expect(relaySwitch().getAttribute('aria-checked')).toBe('true');
  });

  it('rounds hours watched to one decimal', async () => {
    member.watchHours = 92.789;
    await show('u1');
    member.watchHours = 42;

    expect(text()).toContain('92.8');
    expect(text()).not.toContain('92.789');
  });

  it('writes times on the same clock as the feed', async () => {
    const times = (): string[] =>
      [...document.body.querySelectorAll('[data-viewer-message] time')].map((item) =>
        item.textContent?.trim() ?? '');

    await show('u1');

    expect(times().every((time) => !/[AP]M/i.test(time))).toBe(true);

    mounted?.unmount();
    await show('u1', true);

    expect(times().every((time) => /[AP]M/i.test(time))).toBe(true);
  });

  it('says what to do when nobody is selected', async () => {
    await show(null);

    expect(text()).toContain(en.dashboard.chat.viewer.empty);
    expect(calls.filter((call) => !call.path.endsWith('/auth/me'))).toHaveLength(0);
    expect(button('Timeout')).toBeUndefined();
    expect(button('Ban')).toBeUndefined();
  });

  it('shows the chatter on the profile header with a profile hook and the real totals', async () => {
    await show('u1');

    const header = document.body.querySelector('[data-slot="profile-header"]');
    const stats = [...document.body.querySelectorAll('[data-profile-stat] b')].map((item) =>
      item.textContent?.trim());

    expect(header?.querySelector('h2')?.textContent?.trim()).toBe('DukaSoft');

    expect(header?.querySelector('[data-profile-age="account"] dd')?.textContent?.trim())
      .toMatch(/^.+ ago$/);

    expect(document.body.querySelector('[data-viewer-profile]')).not.toBeNull();
    expect(stats).toEqual(['2,811', '42', '9']);
    expect(text()).toContain('6,022');
    expect(text()).toContain('6,627');
    expect(text()).toContain('feathers');
  });

  it('lists only their six latest messages here, newest first', async () => {
    await show('u1');

    const shown = [...document.body.querySelectorAll('[data-viewer-message]')].map(
      (item) => item.querySelector('[data-viewer-text]')?.textContent?.trim(),
    );

    expect(shown).toEqual(['seventh', 'sixth', 'fifth', 'fourth', 'third', 'second']);
    expect(text()).not.toContain('not theirs');
  });

  it('explains that other channels are not available instead of listing them', async () => {
    await show('u1');

    expect(text()).toContain(en.dashboard.chat.viewer.otherUnavailable);
    expect(document.body.querySelector('[data-viewer-other-row]')).toBeNull();
  });

  describe('who may be timed out or banned', () => {
    it('offers both to a moderator on a viewer', async () => {
      signedInAs = 'helper';
      await show('u1');
      expect(button('Timeout')).toBeDefined();
      expect(button('Ban')).toBeDefined();
    });

    it('offers neither on the bot, and no relay switch', async () => {
      const said = line('b1', 'u1', 'NomzBot', 'Raid!', '2026-10-12T18:01:00Z');

      await show('u1', false, [{ ...said, botReplyKind: 'need_to_know' }]);
      expect(button('Timeout')).toBeUndefined();
      expect(button('Ban')).toBeUndefined();
      expect(document.body.querySelector('[data-viewer-relay]')).toBeNull();
    });

    it('offers neither on yourself', async () => {
      signedInAs = 'dukasoft';
      await show('u1');
      expect(button('Timeout')).toBeUndefined();
      expect(button('Ban')).toBeUndefined();
    });

    it('offers neither on the broadcaster', async () => {
      signedInAs = 'helper';
      channelLogin = 'dukasoft';
      await show('u1');
      expect(button('Timeout')).toBeUndefined();
      expect(button('Ban')).toBeUndefined();
    });

    it('offers neither to a moderator on another moderator', async () => {
      signedInAs = 'helper';
      member.isModerator = true;
      await show('u1');
      expect(button('Timeout')).toBeUndefined();
      expect(button('Ban')).toBeUndefined();
    });

    it('offers both to the broadcaster on a moderator', async () => {
      member.isModerator = true;
      await show('u1');
      expect(button('Timeout')).toBeDefined();
      expect(button('Ban')).toBeDefined();
    });
  });

  it('times out for the chosen length in this channel and offers undo', async () => {
    await show('u1');
    await press('Timeout');
    await press('10 min');

    const sent = posts().at(-1);

    expect(sent?.path).toBe('/api/v{version}/channels/{channelId}/moderation/actions');

    expect(sent?.body).toMatchObject({
      action: 'timeout',
      targetUserId: 'u1',
      durationSeconds: 600,
    });

    expect(text()).toContain('DukaSoft timed out for 10 min');

    await press('Undo');

    const undone = posts().at(-1);

    expect(undone?.path).toBe('/api/v{version}/channels/{channelId}/moderation/actions/unban');
    expect(undone?.body).toMatchObject({ targetTwitchUserId: 'u1', scope: 'this_channel' });
    expect(button('Timeout')).toBeDefined();
  });

  it('asks before a ban, cancel sends nothing, confirm bans in this channel only', async () => {
    await show('u1');
    await press('Ban');

    expect(text()).toContain('Ban DukaSoft?');

    await press('Cancel');

    expect(posts()).toHaveLength(0);
    expect(button('Timeout')).toBeDefined();

    await press('Ban');

    const confirm = [...document.body.querySelectorAll<HTMLElement>('[data-viewer-ban-confirm]')];

    confirm[0]?.click();
    await flushPromises();

    expect(posts()).toHaveLength(1);
    expect(posts()[0]?.path).toBe('/api/v{version}/channels/{channelId}/moderation/actions/ban');
    expect(posts()[0]?.body).toMatchObject({ targetTwitchUserId: 'u1', scope: 'this_channel' });
    expect(text()).toContain('DukaSoft is banned');
    expect(button('Unban')).toBeDefined();
  });

  it('says a refused action failed and gives the actions back', async () => {
    actionOk = false;
    await show('u1');
    await press('Timeout');
    await press('1 min');

    expect(document.body.querySelector('[role="alert"]')?.textContent).toContain(
      en.dashboard.chat.viewer.failed,
    );

    expect(button('Timeout')).toBeDefined();
  });

  // Owner 2026-10-14 ("i definitely needed 2 here lol"): the side panel draws the one close button.
  it('draws no close button of its own', async () => {
    await show('u1');

    expect(document.body.querySelector('[data-viewer-close]')).toBeNull();
  });

  // Stoney 2026-11-03: "i want EVERYTHING to have a history state, and a close is a history pop". The length
  // choice and the ban question replace the actions in place, so each takes a step.
  describe('in the history', () => {
    async function showInHistory() {
      const router = await startHistory();
      const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

      mounted = mount(BackHost, {
        attachTo: document.body,
        global: {
          plugins: [router, i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]],
        },
        slots: {
          default: () =>
            h(ViewerPanel, {
              chatter: personOn('twitch', 'u1'),
              channelId: 'c1',
              channelLogin,
              channelPlatform: 'twitch',
              lines: feed,
            }),
        },
      });

      await router.isReady();
      await settle();

      return { router, start: position() };
    }

    it('takes a step for the length choice and Back returns to the actions on the same route', async () => {
      const { router, start } = await showInHistory();

      await press('Timeout');
      await settle();
      expect(button('Timeout')).toBeUndefined();
      expectStepAdded(router, start);

      await pressBack();
      expect(button('Timeout')).toBeDefined();
      expect(position()).toBe(start);
      expect(router.currentRoute.value.fullPath).toBe('/chat');
    });

    it('pops the step when the ban question closes with its own cancel button', async () => {
      const { router, start } = await showInHistory();

      await press('Ban');
      await settle();
      expect(text()).toContain('Ban DukaSoft?');
      expectStepAdded(router, start);

      await press('Cancel');
      await settle();
      expect(button('Timeout')).toBeDefined();
      await expectStepPopped(router, start);
    });

    it('pops the step when the ban is confirmed and the result takes the question place', async () => {
      const { router, start } = await showInHistory();

      await press('Ban');
      await settle();
      expectStepAdded(router, start);

      document.body.querySelector<HTMLElement>('[data-viewer-ban-confirm]')?.click();
      await settle();
      expect(text()).toContain('DukaSoft is banned');
      await expectStepPopped(router, start);
    });
  });
});
