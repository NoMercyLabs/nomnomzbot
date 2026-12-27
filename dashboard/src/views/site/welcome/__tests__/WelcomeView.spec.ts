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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import type { Arrival } from '@/api/arrival';
import { myChannelsQuery } from '@/api/channels';
import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import loginWords from '../../login/i18n/en.json';
import { rememberStart } from '../../login/signInStart';
import words from '../i18n/en.json';
import WelcomeView from '../WelcomeView.vue';

type Sent = { call: string; body: string };

// The API client reads fetch when its module loads, so the fake bot stands in before the page is imported.
const bot = vi.hoisted(() => {
  const held = {
    answer: (_call: string): Response => new Response('{}', { status: 404 }),
    sent: [] as Sent[],
  };

  globalThis.fetch = (async (request: Request) => {
    const call = `${request.method} ${new URL(request.url).pathname.replace('/api/v1/auth/', '')}`;

    held.sent.push({ call, body: await request.text() });

    return held.answer(call);
  }) as typeof fetch;

  return held;
});

const newcomer: Arrival = {
  known: false,
  platform: 'twitch',
  login: 'crumb_tv',
  displayName: 'Crumb',
  channels: [],
};
const helped = {
  id: 'c-1',
  name: 'Biscuit',
  login: 'biscuit_live',
  platform: 'twitch',
  role: 'moderator',
} as const;
const providers = [
  {
    key: 'twitch',
    displayName: 'Twitch',
    flows: ['device_code', 'auth_code'],
    enabled: true,
  },
  {
    key: 'kick',
    displayName: 'Kick',
    flows: ['auth_code_pkce'],
    enabled: true,
  },
] as const;

const text = words.site.welcome;
const assign = vi.fn<(url: string) => void>();
let mounted: VueWrapper | undefined;

function answers(calls: Record<string, () => Response>): void {
  bot.answer = (call) => {
    if (call === 'GET providers')
      return Response.json({ data: providers });

    return calls[call]?.() ?? new Response('{}', { status: 404 });
  };
}

const data = (arrival: Arrival) => (): Response => Response.json({ data: arrival });
const count = (call: string): number => bot.sent.filter((row) => row.call === call).length;
const leftFor = (): URL => new URL(assign.mock.calls.at(-1)![0]);

async function open(address: string = '/welcome'): Promise<{ page: VueWrapper; router: Router }> {
  const blank = { template: '<div />' };
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/welcome', component: WelcomeView },
      { path: '/app', component: blank },
      { path: '/app/u/:channelName', component: blank },
      { path: '/:rest(.*)*', component: blank },
    ],
  });

  await router.push(address);

  const page = mount(WelcomeView, {
    attachTo: document.body,
    global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient }], i18n, router] },
  });

  mounted = page;
  await flushPromises();
  await flushPromises();

  return { page, router };
}

const action = (page: VueWrapper, name: string) => page.get(`[data-action="${name}"]`);

beforeEach(() => {
  bot.sent.length = 0;
  assign.mockClear();
  localStorage.clear();
  sessionStorage.clear();
  queryClient.clear();
  i18n.global.mergeLocaleMessage('en', loginWords);
  i18n.global.mergeLocaleMessage('en', words);
  vi.stubGlobal('isSecureContext', true);
  vi.stubGlobal('location', { ...window.location, assign });
});

afterEach(() => {
  mounted?.unmount();
  mounted = undefined;
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe('a person the bot knows', () => {
  it('goes on to the dashboard at once and never sees the three choices', async () => {
    answers({ 'GET arrival': data({
      ...newcomer,
      known: true,
      ownChannelId: 'c-9',
    }) });

    const { page, router } = await open();

    expect(router.currentRoute.value.path).toBe('/app');
    expect(page.find('[data-action="set-up"]').exists()).toBe(false);
  });

  it('reads why a sign-in failed before going on to the page it was for', async () => {
    rememberStart({
      provider: 'twitch',
      returnTo: '/me/biscuit_live',
      role: 'person',
    });

    answers({ 'GET arrival': data({ ...newcomer, known: true }) });
    const { page, router } = await open('/welcome?error=two_accounts&provider=twitch');

    expect(router.currentRoute.value.path).toBe('/welcome');
    expect(page.get('[role="alert"]').text()).toBe(loginWords.site.login.refusal.two_accounts);

    await action(page, 'go-on').trigger('click');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/me/biscuit_live');
  });
});

describe('a new person', () => {
  it('gets three choices, with the focus on Set up my channel', async () => {
    answers({ 'GET arrival': data(newcomer) });
    const { page } = await open();

    expect(page.get('h1').text()).toBe('Welcome, Crumb');
    expect(document.activeElement).toBe(action(page, 'set-up').element);

    expect(page.findAll('[data-action]').map((item) => item.attributes('data-action'))).toEqual([
      'set-up',
      'moderate',
      'watch',
      'other-platform',
    ]);
  });

  it('makes the channel, drops the old channel list and opens the dashboard', async () => {
    queryClient.setQueryData(myChannelsQuery.queryKey, []);

    answers({
      'GET arrival': data(newcomer),
      'POST arrival/channel': data({
        ...newcomer,
        known: true,
        ownChannelId: 'c-9',
      }),
    });

    const { page, router } = await open();

    await action(page, 'set-up').trigger('click');
    await flushPromises();

    expect(router.currentRoute.value.path).toBe('/app');
    expect(queryClient.getQueryData(myChannelsQuery.queryKey)).toBeUndefined();
    // The answer is stored by the channel itself: a person who cancels must meet this page again.
    expect(count('PUT arrival')).toBe(0);
  });

  it('asks the streamer permissions when they are missing, on the platform of the sign-in', async () => {
    answers({
      'GET arrival': data({ ...newcomer, platform: 'kick' }),
      'POST arrival/channel': () =>
        Response.json({ code: 'STREAMER_PERMISSIONS_NEEDED' }, { status: 409 }),
    });

    const { page } = await open();

    await action(page, 'set-up').trigger('click');
    await flushPromises();

    expect(leftFor().pathname).toBe('/api/v1/auth/kick/authorize');
    expect(leftFor().searchParams.get('role')).toBe('broadcaster');
    expect(leftFor().searchParams.get('return_to')).toBe('/welcome');
  });

  it('offers sign out when another account owns the channel', async () => {
    answers({
      'GET arrival': data(newcomer),
      'POST arrival/channel': () => Response.json({ code: 'TWO_ACCOUNTS' }, { status: 409 }),
      'POST logout': () => Response.json({}),
    });

    const { page, router } = await open();

    await action(page, 'set-up').trigger('click');
    await flushPromises();
    expect(page.get('[role="alert"]').text()).toContain(text.twoAccounts);

    await action(page, 'sign-out').trigger('click');
    await flushPromises();
    expect(count('POST logout')).toBe(1);
    expect(router.currentRoute.value.path).toBe('/login');
  });

  it('sends a person with a deleted channel to the dashboard, where the restore is', async () => {
    answers({
      'GET arrival': data(newcomer),
      'POST arrival/channel': () => Response.json({ code: 'CHANNEL_DELETED' }, { status: 409 }),
    });

    const { page, router } = await open();

    await action(page, 'set-up').trigger('click');
    await flushPromises();
    expect(page.get('[role="alert"]').text()).toContain(text.channelDeleted);

    await action(page, 'open-dashboard').trigger('click');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/app');
  });

  it('makes one channel for a double click', async () => {
    answers({ 'GET arrival': data(newcomer) });
    const { page } = await open();
    const button = action(page, 'set-up').element as HTMLButtonElement;

    button.click();
    button.click();
    await flushPromises();

    expect(count('POST arrival/channel')).toBe(1);
  });

  it('stores Just watch and goes on', async () => {
    answers({
      'GET arrival': data(newcomer),
      'PUT arrival': data({
        ...newcomer,
        known: true,
        intent: 'watch',
      }),
    });

    const { page, router } = await open();

    await action(page, 'watch').trigger('click');
    await flushPromises();

    expect(bot.sent.find((row) => row.call === 'PUT arrival')!.body).toBe('{"intent":"watch"}');
    expect(router.currentRoute.value.path).toBe('/app');
  });

  it('stays and says so when the bot does not store the answer', async () => {
    answers({
      'GET arrival': data(newcomer),
      'PUT arrival': () => new Response('{}', { status: 500 }),
    });

    const { page, router } = await open();

    await action(page, 'watch').trigger('click');
    await flushPromises();

    expect(router.currentRoute.value.path).toBe('/welcome');
    expect(page.get('[role="alert"]').text()).toContain(text.failed);
    expect(action(page, 'watch').attributes('disabled')).toBeUndefined();
  });

  it('links the other platform to this person in one click when there is only one other', async () => {
    answers({ 'GET arrival': data(newcomer) });
    const { page } = await open();

    expect(action(page, 'other-platform').text()).toBe('I already use NomNomz with Kick');
    await action(page, 'other-platform').trigger('click');

    expect(leftFor().pathname).toBe('/api/v1/auth/kick/authorize');
    expect(leftFor().searchParams.get('link')).toBe('true');
    expect(leftFor().searchParams.get('role')).toBe('person');
  });
});

describe('a streamer who came back with the streamer permissions', () => {
  it('gets the channel without another click', async () => {
    rememberStart({
      provider: 'twitch',
      returnTo: '/welcome',
      role: 'broadcaster',
    });

    answers({
      'GET arrival': data(newcomer),
      'POST arrival/channel': data({
        ...newcomer,
        known: true,
        ownChannelId: 'c-9',
      }),
    });

    const { router } = await open();

    expect(count('POST arrival/channel')).toBe(1);
    expect(router.currentRoute.value.path).toBe('/app');
  });

  it('is told what is missing, not sent to the platform again in a circle', async () => {
    rememberStart({
      provider: 'twitch',
      returnTo: '/welcome',
      role: 'broadcaster',
    });

    answers({
      'GET arrival': data(newcomer),
      'POST arrival/channel': () =>
        Response.json({ code: 'STREAMER_PERMISSIONS_NEEDED' }, { status: 409 }),
    });

    const { page } = await open();

    expect(assign).not.toHaveBeenCalled();
    expect(page.get('[role="alert"]').text()).toContain('Twitch did not give');
    expect(action(page, 'set-up').attributes('disabled')).toBeUndefined();
  });

  it('gets no channel after a refusal', async () => {
    rememberStart({
      provider: 'twitch',
      returnTo: '/welcome',
      role: 'broadcaster',
    });

    answers({ 'GET arrival': data(newcomer) });
    const { page } = await open('/welcome?error=refused&provider=twitch');

    expect(count('POST arrival/channel')).toBe(0);
    expect(page.get('[role="alert"]').text()).toContain('You did not allow NomNomz on Twitch.');
  });
});

describe('Help moderate', () => {
  it('gives a sentence with the platform and the login, and lists a channel when one appears', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let now: Arrival = newcomer;

    answers({ 'GET arrival': () => Response.json({ data: now }) });
    const { page, router } = await open();

    await action(page, 'moderate').trigger('click');
    await flushPromises();
    expect(page.get('[data-slot="ask-streamer"]').text()).toContain('crumb_tv');
    expect(page.get('[data-slot="ask-streamer"]').text()).toContain('Twitch');
    expect(page.find('[data-slot="helped-channels"]').exists()).toBe(false);

    now = {
      ...newcomer,
      known: true,
      channels: [helped],
    };

    await vi.advanceTimersByTimeAsync(6000);
    await flushPromises();

    // The page does not run away while the person reads it.
    expect(router.currentRoute.value.path).toBe('/welcome');
    const link = page.get('[data-slot="helped-channels"] a');

    expect(link.text()).toContain('Biscuit');
    expect(link.attributes('href')).toBe('/app/u/biscuit_live');
  });
});

describe('a bot that does not answer', () => {
  it('says so and asks again on Try again', async () => {
    answers({ 'GET arrival': () => new Response('{}', { status: 400 }) });
    const { page } = await open();

    expect(page.get('[role="alert"]').text()).toContain(text.unreachable);

    answers({ 'GET arrival': data(newcomer) });
    await page.get('[data-notice-retry]').trigger('click');
    await flushPromises();
    expect(page.find('[data-action="set-up"]').exists()).toBe(true);
  });
});
