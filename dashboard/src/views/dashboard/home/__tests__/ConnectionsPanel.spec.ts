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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import ConnectionsPanel from '../components/ConnectionsPanel.vue';
import en from '../i18n/en.json';

type Call = {
  method: string;
  path: string;
  body?: unknown;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let answers: Record<string, () => Answer> = {};

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const integration = (
  provider: string,
  connected: boolean,
  accountName: string | null,
) => ({
  provider,
  connected,
  accountName,
  grantedScopeSets: [],
  capabilities: {},
  needsReauth: false,
  loginOnly: false,
  decryptFailed: false,
}) as const satisfies Record<string, unknown>;

function freshAnswers() {
  return {
    '/integrations/status': () =>
      ok([
        integration('twitch', true, 'Stoney_Eagle'),
        integration('kick', false, null),
        integration('youtube', false, null),
        integration('spotify', true, 'stoney'),
        integration('discord', false, null),
      ]),
    '/bot/status': () => ok({ connected: true, displayName: 'NoMercyBot_' }),
    '/stats': () => ok({ isLive: true, platformsLive: ['twitch'] }),
  } as const satisfies Record<string, () => Answer>;
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      calls.push({ method: 'GET', path });
      const match = Object.keys(answers).find((suffix) => path.endsWith(suffix));

      return match
        ? answers[match]!()
        : ok(null);
    },
    POST: async (path: string, options: { body?: unknown }) => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
      });

      return ok({ authorizeUrl: 'https://id.kick.com/oauth/authorize?x=1' });
    },
  },
}));

const denied = vi.hoisted(() => ({ keys: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => !denied.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({
      login: 'stoney_eagle',
      displayName: 'Stoney_Eagle',
      isLive: true,
    }),
  }),
}));

const assign = vi.fn<(url: string) => void>();

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  calls.length = 0;
  denied.keys = [];
  answers = freshAnswers();
  assign.mockClear();
  vi.stubGlobal('location', { ...window.location, assign });
  vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/settings/integrations',
        name: 'dashboard-settings-integrations',
        component: { template: '<div />' },
      },
    ],
  });

  mounted = mount(ConnectionsPanel, {
    attachTo: document.body,
    global: {
      plugins: [
        router,
        i18n,
        pinia,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await settle();
}

const group = (name: string): HTMLElement =>
  document.body.querySelector<HTMLElement>(`[data-connections-group="${name}"]`) as HTMLElement;
const row = (name: string): HTMLElement =>
  document.body.querySelector<HTMLElement>(`[data-connection="${name}"]`) as HTMLElement;
const buttonIn = (root: HTMLElement, label: string): HTMLElement =>
  [...root.querySelectorAll<HTMLElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLElement;

describe('ConnectionsPanel', () => {
  it('lists Twitch with its live line, then Kick and YouTube, in the platforms group', async () => {
    await open();

    const platforms = group('platforms');

    expect(platforms.querySelectorAll('[data-connection]')).toHaveLength(3);
    expect(row('twitch').textContent).toContain('Stoney_Eagle · Live');
    expect(platforms.contains(row('kick'))).toBe(true);
    expect(platforms.contains(row('youtube'))).toBe(true);
  });

  it('says Offline for Twitch when the stream is not live', async () => {
    answers['/stats'] = () => ok({ isLive: false, platformsLive: [] });
    await open();

    expect(row('twitch').textContent).toContain('Stoney_Eagle · Offline');
    expect(row('twitch').textContent).not.toContain('Live');
  });

  it('takes each platform live state from its own entry, not from the Twitch stream', async () => {
    answers['/integrations/status'] = () =>
      ok([integration('twitch', true, 'Stoney_Eagle'), integration('youtube', true, 'NoMercy')]);

    await open();

    expect(row('twitch').textContent).toContain('Stoney_Eagle · Live');
    expect(row('youtube').textContent).toContain('NoMercy · Offline');
  });

  it('shows the YouTube quota left on the YouTube row only', async () => {
    answers['/integrations/status'] = () =>
      ok([integration('twitch', true, 'Stoney_Eagle'), integration('youtube', true, 'NoMercy')]);

    answers['/stats'] = () =>
      ok({
        isLive: false,
        platformsLive: [],
        youTubeQuotaRemaining: 8400,
      });

    await open();

    expect(row('youtube').textContent).toContain('NoMercy · Offline · 8,400 quota left');
    expect(row('twitch').textContent).not.toContain('quota');
  });

  it('shows no quota text when the stats carry no YouTube quota', async () => {
    answers['/integrations/status'] = () =>
      ok([integration('twitch', true, 'Stoney_Eagle'), integration('youtube', true, 'NoMercy')]);

    await open();

    expect(row('youtube').textContent).not.toContain('quota');
  });

  it('shows Not connected with an outline Connect button for a platform that is not connected', async () => {
    await open();

    expect(row('kick').textContent).toContain('Not connected');
    expect(buttonIn(row('kick'), 'Connect').dataset.variant).toBe('outline');
    expect(buttonIn(row('youtube'), 'Connect')).toBeTruthy();
    expect(buttonIn(row('twitch'), 'Connect')).toBeUndefined();
  });

  it('puts the bot and the services under Bot and services', async () => {
    await open();

    const services = group('services');

    expect(document.body.textContent).toContain('Bot and services');
    expect(services.contains(row('bot'))).toBe(true);
    expect(row('bot').textContent).toContain('NoMercyBot_');
    expect(services.contains(row('spotify'))).toBe(true);
    expect(services.querySelector('[data-connection="twitch"]')).toBeNull();
    expect(services.querySelector('[data-connection="kick"]')).toBeNull();
  });

  // JeroenLabs: after the own-bot sign-in failed, the card still said "Connected". The shared bot is in chat,
  // but it is not the channel's own account, and the row has to say which one it is.
  it('calls the shared bot the shared bot, not Connected', async () => {
    answers['/bot/status'] = () =>
      ok({
        connected: true,
        usesSharedBot: true,
        displayName: 'NoMercyBot_',
      });

    await open();

    expect(row('bot').textContent).toContain(en.dashboard.home.connections.botShared);
    expect(row('bot').textContent).not.toContain(en.dashboard.home.connections.connected);
  });

  it('calls the channel\'s own bot account Connected', async () => {
    answers['/bot/status'] = () =>
      ok({
        connected: true,
        usesSharedBot: false,
        displayName: 'MyOwnBot',
      });

    await open();

    expect(row('bot').textContent).toContain(en.dashboard.home.connections.connected);
    expect(row('bot').textContent).not.toContain(en.dashboard.home.connections.botShared);
  });

  // A moderator may not read the bot status; the read would be refused and show a load error.
  it('neither reads nor shows the bot row without channelbot:read', async () => {
    denied.keys = ['channelbot:read'];

    await open();

    expect(row('spotify')).not.toBeNull();
    expect(row('bot')).toBeNull();
    expect(calls.some((call) => call.path.endsWith('/bot/status'))).toBe(false);
  });

  it('starts the connect flow for Kick and sends the browser to the page the bot answers', async () => {
    await open();

    buttonIn(row('kick'), 'Connect').click();
    await settle();

    const post = calls.find((call) => call.method === 'POST');

    expect(post?.path).toContain('/integrations/{provider}/connect');
    expect(post?.body).toMatchObject({ scopeSetKey: 'kick.chat' });
    expect(assign).toHaveBeenCalledWith('https://id.kick.com/oauth/authorize?x=1');
  });

  it('runs the Kick connect in a popup and leaves this tab where it is', async () => {
    const opener = vi.fn<typeof window.open>().mockReturnValue({ closed: false } as Window);

    vi.stubGlobal('open', opener);
    await open();

    buttonIn(row('kick'), 'Connect').click();
    await settle();

    expect(opener).toHaveBeenCalledWith(
      'https://id.kick.com/oauth/authorize?x=1',
      'nnz-oauth',
      expect.stringContaining('popup=yes'),
    );

    expect(assign).not.toHaveBeenCalled();
  });

  // Stoney, 2026-12-27: rows that say "Not connected" with nothing to press ("why do i always have to point things out").
  it('leaves out a service that is off and links once to the page that adds one', async () => {
    await open();

    expect(row('discord')).toBeNull();
    expect(row('spotify').querySelector('a')).toBeNull();

    const more = document.body.querySelector('[data-connections-more]');

    expect(more?.textContent?.trim()).toBe('Add a service');
    expect(more?.getAttribute('href')).toBe('/app/settings/integrations');
  });

  it('puts a service that needs a new sign-in above the ones that run', async () => {
    answers['/integrations/status'] = () =>
      ok([
        integration('discord', true, 'NoMercy'),
        { ...integration('spotify', false, 'stoney'), needsReauth: true },
      ]);

    await open();

    const order = [...group('services').querySelectorAll<HTMLElement>('[data-connection]')]
      .map((item) => item.dataset.connection);

    expect(order).toEqual(['bot', 'spotify', 'discord']);
  });

  it('says Sign in again for a dead sign-in, Twitch too, and links to the page that renews it', async () => {
    const dead = ['twitch', 'youtube', 'spotify'];

    answers['/integrations/status'] = () =>
      ok(dead.map((provider) => ({ ...integration(provider, false, 'stoney'), needsReauth: true })));

    await open();

    for (const provider of dead) {
      expect(row(provider).textContent).toContain('Sign in again');
      expect(row(provider).querySelector('a')?.getAttribute('href')).toBe('/app/settings/integrations');
    }
  });

  it('offers no way to connect without integration:write', async () => {
    denied.keys = ['integration:write'];
    await open();

    expect(document.body.querySelector('[data-connections-more]')).toBeNull();
    expect(buttonIn(row('kick'), 'Connect')).toBeUndefined();
  });
});
