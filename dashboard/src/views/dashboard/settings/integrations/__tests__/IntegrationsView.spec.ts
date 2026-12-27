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
import { computed } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { integrationsKey, spotifyCredentialsKey } from '@/api/integrations';
import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';
import common from '@/i18n/locales/en.json';
import { settingsNav } from '@/layouts/dashboard/settingsNavigation';
import { configDomainKeys } from '@/realtime/configDomains';

import { dashboardSettingsRoutes } from '../../route';
import supporters from '../../../supporters/i18n/en.json';
import { answerHeldKeys } from '../../__tests__/heldKeys';
import IntegrationsView from '../IntegrationsView.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

type Call = { path: string; init: { params?: { path?: Record<string, string> }; body?: unknown } };

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  POST: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  PUT: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  DELETE: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  use: (): undefined => undefined,
}));

vi.mock('@/api/client', () => ({ client: http }));

const toasts = vi.hoisted(() => ({
  success: vi.fn<(message: string) => void>(),
  warning: vi.fn<(message: string) => void>(),
}));

vi.mock('vue-sonner', () => ({ toast: toasts }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

const base = '/api/v{version}/channels/{channelId}/integrations';
const ok = (data: unknown): Answer => ({ data: { data }, response: { ok: true, status: 200 } });

let mounted: VueWrapper | null = null;
let held: string[] = [];
const ownClientId = 'spotify-client-9f2a';
const spotifyGuide = [
  'Create an app at https://developer.spotify.com/dashboard.',
  'Add the Redirect URI: https://bot.example/api/v1/integrations/spotify/callback',
  'Copy the Client ID and Client Secret.',
];
let spotifySignInDead = true;
let withKick = false;
let withObs = false;
let obsLinked = false;
let withCustomBot = false;
let youtubeConnected = true;
let youtubeGranted = ['youtube.manage'];
let spotifyStored = {
  clientId: ownClientId as string | null,
  hasClientSecret: true,
  hasSharedApp: false,
};

beforeEach(() => {
  spotifySignInDead = true;
  withKick = false;
  withObs = false;
  obsLinked = false;
  withCustomBot = false;
  youtubeConnected = true;
  youtubeGranted = ['youtube.manage'];

  for (const verb of [http.GET, http.POST, http.PUT, http.DELETE]) {
    verb.mockReset();
  }

  spotifyStored = {
    clientId: ownClientId,
    hasClientSecret: true,
    hasSharedApp: false,
  };

  http.GET.mockImplementation(async (path) => {
    if (path === `${base}/status`) {
      return ok([
        {
          provider: 'spotify',
          connected: true,
          accountName: 'stoney',
          // Holds the streaming permission, so the row has nothing extra to offer.
          grantedScopeSets: ['spotify.playback', 'spotify.streaming'],
          capabilities: {
            playback: true,
            library: false,
            premium: true,
          },
          needsReauth: true,
          loginOnly: false,
          decryptFailed: false,
        },
        {
          provider: 'twitch',
          connected: true,
          grantedScopeSets: [],
          capabilities: {},
          needsReauth: false,
        },
        {
          provider: 'youtube',
          connected: true,
          accountName: 'Stoney',
          grantedScopeSets: youtubeGranted,
          capabilities: {},
          needsReauth: false,
        },
      ]);
    }

    if (path === `${base}/spotify/credentials`)
      return ok(spotifyStored);

    if (path === '/api/v{version}/system/setup/wizard')
      return ok({ steps: [{ key: 'spotify', instructions: spotifyGuide }] });

    if (path === `${base}/{integrationId}/blast-radius`) {
      return ok({
        isMinimum: true,
        totalReferences: 3,
        categories: [
          {
            categoryKey: 'blast_radius_category_pipeline_steps',
            count: 3,
            sample: ['Song request', 'Now playing'],
          },
        ],
      });
    }

    return ok({
      integrations: [
        {
          id: 'twitch',
          name: 'Twitch',
          category: 'platform',
          description: 'Main account.',
          connected: true,
        },
        {
          id: 'spotify',
          name: 'Spotify',
          category: 'music',
          description: 'Plays music.',
          // The server never calls a dead sign-in connected.
          connected: false,
          needsReauth: spotifySignInDead,
          connectedAs: 'stoney',
          lastSync: '2026-10-01T10:00:00Z',
        },
        ...(withKick
          ? [{
              id: 'kick',
              name: 'Kick',
              category: 'platform',
              description: 'Chat on Kick.',
              connected: true,
            }]
          : []),
        {
          id: 'youtube',
          name: 'YouTube',
          category: 'platform',
          description: 'Live chat.',
          connected: youtubeConnected,
        },
        {
          id: 'patreon',
          name: 'Patreon',
          category: 'supporters',
          description: 'Tiers.',
          connected: false,
        },
        {
          id: 'shopify',
          name: 'Shopify',
          category: 'shop',
          description: 'Orders.',
          connected: false,
        },
        // The server hands the own-bot row an API address; that address needs a sign-in header, so a popup on it ends in 401.
        ...(withCustomBot
          ? [{
              id: 'custom_bot',
              name: 'Custom Bot',
              category: 'platform',
              description: 'Your own bot account.',
              connected: false,
              oauthUrl: 'http://pi.local:5080/api/v1/channels/c1/bot/connect',
            }]
          : []),
        ...(withObs
          ? [{
              id: 'obs',
              name: 'OBS',
              category: 'streaming',
              description: 'Scenes.',
              connected: obsLinked,
            }]
          : []),
      ],
    });
  });

  held = ['integration:read', 'integration:write', 'twitch:diagnostics:read'];

  answerHeldKeys(http.GET, () => held);

  http.POST.mockResolvedValue(ok({ authorizeUrl: 'https://auth.example/go', state: 's' }));

  http.PUT.mockImplementation(async (_path, init) => {
    const body = (init as Call['init']).body as { clientId: string };

    spotifyStored = {
      ...spotifyStored,
      clientId: body.clientId,
      hasClientSecret: true,
    };

    return ok(spotifyStored);
  });

  http.DELETE.mockResolvedValue({ response: { ok: true, status: 204 } });

  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', supporters);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } }),
): Promise<QueryClient> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/obs',
        name: 'dashboard-obs',
        component: { template: '<div />' },
      },
      {
        path: '/app/settings/white-label-bot',
        name: 'dashboard-settings-white-label-bot',
        component: { template: '<div />' },
      },
    ],
  });

  mounted = mount(IntegrationsView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();

  return queries;
}

async function click(el: Element | null): Promise<void> {
  (el as HTMLElement).click();
  await settle();
}

const row = (id: string): HTMLElement =>
  document.body.querySelector<HTMLElement>(`[data-integration="${id}"]`) as HTMLElement;
const action = (id: string, name: string): HTMLElement | null =>
  row(id).querySelector(`[data-action="${name}"]`);

const field = (name: string): HTMLInputElement | null =>
  document.body.querySelector<HTMLInputElement>(`input[name="${name}"]`);
const dialog = (): HTMLElement | null => document.body.querySelector<HTMLElement>('[role="dialog"]');
const submitButton = (): HTMLButtonElement | null =>
  document.body.querySelector<HTMLButtonElement>('[data-form-action]');

async function type(name: string, value: string): Promise<void> {
  const input = field(name) as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input'));
  await settle();
}

describe('Integrations page', () => {
  it('splits the services in use from the ones you can add', async () => {
    await open();

    const idsIn = (group: string): (string | null)[] =>
      [...document.body.querySelectorAll(`[data-integration-group="${group}"] [data-integration]`)]
        .map((item) => item.getAttribute('data-integration'));

    expect(idsIn('inUse')).toEqual(['spotify', 'twitch', 'youtube']);
    expect(idsIn('available')).toEqual(['patreon', 'shopify']);
  });

  it('flips the order of the services, and sorts them by kind', async () => {
    localStorage.clear();
    await open();

    const idsIn = (group: string): (string | null)[] =>
      [...document.body.querySelectorAll(`[data-integration-group="${group}"] [data-integration]`)]
        .map((item) => item.getAttribute('data-integration'));

    (document.body.querySelector('[data-list-sort-flip]') as HTMLElement).click();
    await settle();
    expect(idsIn('inUse')).toEqual(['youtube', 'twitch', 'spotify']);

    const byCategory = en.dashboard.settings.integrations.sort.category;
    const kind = [...document.body.querySelectorAll('[data-list-sort] [data-segmented] button')]
      .find((button) => button.textContent?.trim() === byCategory);

    (kind as HTMLElement).click();
    await settle();
    // Kinds: music (Spotify) before platform (Twitch, YouTube).
    expect(idsIn('inUse')).toEqual(['spotify', 'twitch', 'youtube']);
  });

  // Stoney 2026-12-07: "There is no uniformity in the actions a user can perform."
  it('gives every row the same actions in the same style', async () => {
    withObs = true;
    held = [...held, 'obs:config:write'];
    await open();

    const words = en.dashboard.settings.integrations;
    const buttonsOf = (id: string): (string | undefined)[] =>
      [...row(id).querySelectorAll('[data-action]')].map((item) => item.textContent?.trim());

    const { reconnect } = common.common.connection;

    for (const id of ['twitch', 'spotify', 'youtube']) {
      expect([id, ...buttonsOf(id)]).toEqual([id, reconnect, words.disconnect]);
    }

    for (const id of ['patreon', 'shopify', 'obs']) {
      expect([id, ...buttonsOf(id)]).toEqual([id, words.connect]);
    }

    const variants = [...document.body.querySelectorAll('[data-integration] [data-action]')]
      .map((item) => item.getAttribute('data-variant'));

    expect(new Set(variants)).toEqual(new Set(['outline']));
  });

  it('lists each service with its state and account', async () => {
    await open();

    expect(row('spotify').textContent).toContain('Spotify');
    expect(row('spotify').textContent).toContain('stoney');
    expect(row('spotify').textContent).toContain(common.common.connection.signInAgain);
    expect(row('patreon').textContent).toContain(common.common.connection.disconnected);
  });

  it('draws every service through the connection row: attention for a sign-in to redo, connected, disconnected', async () => {
    await open();

    const rows = Array.from(document.body.querySelectorAll('[data-integration]'));
    const stateOf = (id: string): string | null => row(id).getAttribute('data-state');
    const toneOf = (id: string): string | null =>
      row(id).querySelector('[data-slot="status-badge"]')?.getAttribute('data-tone') ?? null;

    expect(rows).toHaveLength(5);
    expect(rows.every((item) => item.getAttribute('data-slot') === 'connection-row')).toBe(true);
    expect([stateOf('spotify'), toneOf('spotify')]).toEqual(['attention', 'attention']);
    expect([stateOf('youtube'), toneOf('youtube')]).toEqual(['connected', 'ok']);
    expect([stateOf('patreon'), toneOf('patreon')]).toEqual(['disconnected', 'off']);
  });

  it('shows the brand logo of every service that has one', async () => {
    withObs = true;
    await open();

    const icon = (id: string): Element | null =>
      row(id).querySelector('[data-slot="connection-logo"] [data-slot="provider-icon"]');

    // Stoney 2026-12-07: "Spotify and Discord and OBS do not have their brand logos next to their name."
    for (const id of ['spotify', 'patreon', 'shopify', 'youtube', 'obs']) {
      expect(icon(id)).toBeNull();
      expect(row(id).querySelector('[data-slot="connection-logo"] svg')).not.toBeNull();
    }
  });

  it('keeps Disconnect neutral at rest and destructive only on hover and focus', async () => {
    await open();

    const disconnect = action('youtube', 'disconnect')!;

    expect(disconnect.classList.contains('text-destructive')).toBe(false);
    expect(disconnect.classList.contains('hover:text-destructive')).toBe(true);
    expect(disconnect.classList.contains('focus-visible:text-destructive')).toBe(true);
  });

  it('opens the OBS page from its Connect button', async () => {
    withObs = true;
    held = [...held, 'obs:config:write'];
    await open();

    expect(action('obs', 'connect')?.getAttribute('href')).toBe('/app/obs');
  });

  it('sends a linked OBS to its own page and offers no Disconnect the server would refuse', async () => {
    withObs = true;
    obsLinked = true;
    held = [...held, 'obs:config:write'];
    await open();

    expect(action('obs', 'connect')?.getAttribute('href')).toBe('/app/obs');
    expect(action('obs', 'disconnect')).toBeNull();
  });

  it('disconnects Kick through the route that also removes its webhooks', async () => {
    withKick = true;
    await open();
    await click(action('kick', 'disconnect'));
    await click(document.body.querySelector('[data-confirm-action]'));

    expect(http.POST).toHaveBeenCalledWith(`${base}/{provider}/disconnect`, {
      params: {
        path: {
          channelId: 'c1',
          provider: 'kick',
          version: '1',
        },
      },
    });

    expect(http.DELETE).not.toHaveBeenCalled();
  });

  it('offers no OBS Connect to someone who may not link OBS', async () => {
    withObs = true;
    await open();

    expect(action('obs', 'connect')).toBeNull();
  });

  // JeroenLabs, self-host: "HTTP ERROR 401 in a popup" when connecting a custom bot account.
  it('sends the own-bot Connect to the bot page and never opens the API address in a popup', async () => {
    const popup = vi.fn<typeof window.open>().mockReturnValue(null);

    vi.stubGlobal('open', popup);
    withCustomBot = true;
    held = [...held, 'channelbot:connect'];
    await open();

    expect(action('custom_bot', 'connect')?.getAttribute('href')).toBe('/app/settings/white-label-bot');

    await click(action('custom_bot', 'connect'));

    expect(popup).not.toHaveBeenCalled();
  });

  it('hides the own-bot Connect from someone who may not connect a bot', async () => {
    withCustomBot = true;
    await open();

    expect(action('custom_bot', 'connect')).toBeNull();
  });

  it('connects a service with its scope set and the page to come back to', async () => {
    const assign = vi.fn<(url: string) => void>();

    vi.stubGlobal('location', {
      ...window.location,
      href: 'http://app/settings',
      assign,
    });

    vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));

    await open();
    await click(action('patreon', 'connect'));

    const [path, init] = http.POST.mock.calls[0] as [string, Call['init']];

    expect(path).toBe(`${base}/{provider}/connect`);
    expect(init.params?.path).toMatchObject({ channelId: 'c1', provider: 'patreon' });

    expect(init.body).toMatchObject({
      scopeSetKey: 'patreon.supporters',
      returnUrl: 'http://app/settings',
    });

    expect(assign).toHaveBeenCalledWith('https://auth.example/go');
    vi.unstubAllGlobals();
  });

  // Stoney 2026-11-10: "we need analytics and all those features we have from twitch to match". The member list
  // and the analytics are their own permissions, asked for after the connect.
  it('names the YouTube permissions that Reconnect adds, and nothing when all are allowed', async () => {
    youtubeGranted = ['youtube.manage', 'youtube.analytics'];
    await open();

    const names = en.dashboard.settings.integrations.scopeSetNames;
    const offers = row('youtube').querySelector('[data-slot="offers"]')?.textContent;

    expect(offers).toContain(names.youtube_members);
    expect(offers).not.toContain(names.youtube_analytics);
    mounted?.unmount();
    document.body.innerHTML = '';

    youtubeGranted = ['youtube.manage', 'youtube.analytics', 'youtube.members'];
    await open();
    expect(row('youtube').querySelector('[data-slot="offers"]')).toBeNull();
  });

  // Stoney 2026-11-10: "and the server is not asking for more youtube permissions". Reconnect asked for the
  // two base permissions only, and the extra ones sat behind Details.
  it('asks for the base and every extra YouTube permission when a connected channel reconnects', async () => {
    vi.stubGlobal('location', {
      ...window.location,
      href: 'http://app/settings',
      assign: vi.fn<(url: string) => void>(),
    });

    vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));

    await open();
    await click(action('youtube', 'connect'));

    const [, init] = http.POST.mock.calls[0] as [string, Call['init']];

    expect(init.body).toMatchObject({ scopeSetKey: 'youtube.manage+youtube.members+youtube.analytics' });
    vi.unstubAllGlobals();
  });

  it('offers no extra permission on a service that is not connected', async () => {
    await open();

    expect(row('patreon').querySelector('[data-slot="offers"]')).toBeNull();
  });

  it('asks for the shop name before Shopify connects and sends it', async () => {
    vi.stubGlobal('location', { ...window.location, assign: vi.fn<(url: string) => void>() });
    vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));
    await open();

    await click(action('shopify', 'connect'));
    expect(submitButton()?.disabled).toBe(true);
    await type('shopDomain', 'my-shop');
    await click(submitButton());

    const call = http.POST.mock.calls[0] as [string, Call['init']];

    expect(call[1].body).toMatchObject({
      scopeSetKey: 'shopify.orders',
      shopDomain: 'my-shop',
    });

    vi.unstubAllGlobals();
  });

  // Stoney 2026-12-07: "the user should be able to disconnect Twitch if they have YouTube connected like I have".
  it('disconnects Twitch while YouTube is connected, and says what stops', async () => {
    await open();
    expect((action('twitch', 'disconnect') as HTMLButtonElement).disabled).toBe(false);
    expect(row('twitch').querySelector('[data-slot="last-platform"]')).toBeNull();

    await click(action('twitch', 'disconnect'));

    expect(document.body.querySelector('[role="alertdialog"]')?.textContent)
      .toContain(en.dashboard.settings.integrations.confirm.twitch);
  });

  it('keeps the only streaming platform connected and says why', async () => {
    youtubeConnected = false;
    await open();

    expect((action('twitch', 'disconnect') as HTMLButtonElement).disabled).toBe(true);

    expect(row('twitch').querySelector('[data-slot="last-platform"]')?.textContent?.trim())
      .toBe(en.dashboard.settings.integrations.lastPlatform);

    expect((action('spotify', 'disconnect') as HTMLButtonElement).disabled).toBe(false);
  });

  it('opens the Twitch permission steps from its Reconnect button', async () => {
    await open();
    await click(action('twitch', 'connect'));

    expect(document.body.querySelector('[data-slot="regrant-dialog"]')).not.toBeNull();
  });

  it('shows what stops working before disconnect, and sends the delete only after the confirm', async () => {
    await open();
    await click(action('spotify', 'disconnect'));

    expect(http.GET).toHaveBeenCalledWith(`${base}/{integrationId}/blast-radius`, {
      params: {
        path: {
          channelId: 'c1',
          integrationId: 'spotify',
          version: '1',
        },
      },
    });

    expect(http.DELETE).not.toHaveBeenCalled();

    expect(document.body.textContent)
      .toContain('At least 3 pipeline steps: Song request, Now playing');

    expect(document.body.textContent).not.toContain('blast_radius_category');

    const confirm = [...document.body.querySelectorAll('[role="alertdialog"] button')].find(
      (button) => button.textContent?.trim() === en.dashboard.settings.integrations.disconnect,
    );

    await click(confirm ?? null);

    expect(http.DELETE).toHaveBeenCalledWith(`${base}/{integrationId}`, {
      params: {
        path: {
          channelId: 'c1',
          integrationId: 'spotify',
          version: '1',
        },
      },
    });
  });

  it('shows the refusal reason when the disconnect fails', async () => {
    await open();

    http.DELETE.mockResolvedValueOnce({
      error: { detail: 'Still in use.' },
      response: { ok: false, status: 400 },
    });

    await click(action('spotify', 'disconnect'));

    const confirm = [...document.body.querySelectorAll('[role="alertdialog"] button')].find(
      (button) => button.textContent?.trim() === en.dashboard.settings.integrations.disconnect,
    );

    await click(confirm ?? null);

    expect(document.body.querySelector('[role="alert"]')?.textContent).toContain('Still in use.');
  });

  describe('take back all access', () => {
    const words = en.dashboard.settings.integrations.revokeAll;
    const listReads = (): number => http.GET.mock.calls.filter(([path]) => path === base).length;
    const revokeButton = (): HTMLElement | null =>
      document.body.querySelector<HTMLElement>('[data-action="revoke-all"]');
    const confirmButton = (): Element | null =>
      [...document.body.querySelectorAll('[role="alertdialog"] button')]
        .find((button) => button.textContent?.trim() === words.action) ?? null;

    beforeEach(() => {
      held = [...held, 'integration:revoke-all'];
      toasts.success.mockReset();
      toasts.warning.mockReset();
    });

    it('asks first, then sends one delete for the channel and reads the list again', async () => {
      await open();

      const readsBefore = listReads();

      await click(revokeButton());

      expect(http.DELETE).not.toHaveBeenCalled();
      expect(document.body.querySelector('[role="alertdialog"]')?.textContent).toContain(words.description);

      await click(confirmButton());

      expect(http.DELETE.mock.calls).toEqual([[base, { params: { path: { channelId: 'c1', version: '1' } } }]]);
      expect(listReads()).toBe(readsBefore + 1);
    });

    const linesLeft = (group: string): string[] =>
      [...document.body.querySelectorAll(`[data-access-left="${group}"] li`)]
        .map((line) => line.textContent?.trim() ?? '');

    async function takeBack(result: Record<string, unknown>): Promise<void> {
      await open();
      http.DELETE.mockResolvedValueOnce(ok(result));
      await click(revokeButton());
      await click(confirmButton());
    }

    it('names everything that ends before the streamer confirms', async () => {
      await open();
      await click(revokeButton());

      const lines = [...document.body.querySelectorAll('[role="alertdialog"] li')]
        .map((line) => line.textContent?.trim());

      expect(lines).toEqual(Object.values(words.ends));
      expect(lines.join(' ')).toContain('Every API key stops working');
    });

    it('says plainly that all is done only when nothing is left', async () => {
      await takeBack({ connectionsRevoked: 3, providerRevokeFailures: [] });

      expect(toasts.success.mock.calls).toEqual([[words.done]]);
      expect(document.body.querySelector('[data-slot="access-left"]')).toBeNull();
    });

    it('lists what is left per kind, in words, and shows no plain success', async () => {
      await takeBack({
        connectionsRevoked: 3,
        providerRevokeFailures: ['kick', 'twitch_bot'],
        removeByHand: ['spotify', 'kofi', 'azure_tts', 'vts', 'discord_server'],
        notEnded: ['outbound_webhooks', 'youtube'],
      });

      expect(linesLeft('refused')).toEqual(['Kick', 'Your own bot on Twitch']);
      expect(linesLeft('notEnded')).toEqual(['Webhooks to other services', 'YouTube']);

      expect(linesLeft('byHand')).toEqual([
        'Spotify: remove this bot from the connected apps in your account.',
        'Ko-fi: remove the webhook or make a new key in your account.',
        'Azure text-to-speech: delete the key in your account.',
        'VTube Studio: remove this bot from the plugin list.',
        'Discord: remove the bot from your server.',
      ]);

      expect(toasts.success).not.toHaveBeenCalled();
      expect(document.body.querySelector('[role="alertdialog"]')).toBeNull();
    });

    it('shows only the kinds that have something left', async () => {
      await takeBack({
        connectionsRevoked: 1,
        providerRevokeFailures: [],
        removeByHand: ['spotify'],
      });

      const kinds = [...document.body.querySelectorAll<HTMLElement>('[data-access-left]')]
        .map((group) => group.dataset.accessLeft);

      expect(kinds).toEqual(['byHand']);
    });

    it('shows the reason when the server refuses, and the dialog stays open', async () => {
      // The dialog reads a refusal from the app's own query client.
      await open(queryClient);

      http.DELETE.mockResolvedValueOnce({
        error: { detail: 'Only the broadcaster may do this.' },
        response: { ok: false, status: 403 },
      });

      await click(revokeButton());
      await click(confirmButton());

      expect(document.body.querySelector('[role="alertdialog"] [role="alert"]')?.textContent)
        .toContain('Only the broadcaster may do this.');

      expect(toasts.success).not.toHaveBeenCalled();
    });

    it('is absent without the permission', async () => {
      held = ['integration:read', 'integration:write', 'twitch:diagnostics:read'];
      await open();

      expect(revokeButton()).toBeNull();
    });
  });

  it('shows the error state when the list cannot load', async () => {
    http.GET.mockResolvedValue({ error: {}, response: { ok: false, status: 500 } });
    await open();

    expect(document.body.textContent).toContain(en.dashboard.settings.integrations.loadFailed);
  });
});

describe('Integrations page without the write key', () => {
  it('lists the services and their state but offers no connect, disconnect or own-app form', async () => {
    held = ['integration:read'];
    await open();

    expect(row('spotify').textContent).toContain('stoney');
    expect(action('patreon', 'connect')).toBeNull();
    expect(action('spotify', 'disconnect')).toBeNull();
    expect(document.body.querySelector('[data-action="save-spotify"]')).toBeNull();
    expect(document.body.querySelector('input[name="clientSecret"]')).toBeNull();
  });
});

describe('Spotify connect', () => {
  const words = en.dashboard.settings.integrations.details;

  beforeEach(() => {
    vi.stubGlobal('location', { ...window.location, assign: vi.fn<(url: string) => void>() });
    vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  // Stoney 2026-12-07: "that Spotify thing is way too big."
  it('keeps the app out of the row', async () => {
    await open();

    expect(dialog()).toBeNull();
    expect(row('spotify').querySelector('[data-slot="connection-credential"]')).toBeNull();
    expect(row('spotify').querySelector('[data-slot="connection-detail"]')).toBeNull();
  });

  it('reconnects with the saved app: the secret stays hidden and nothing is saved again', async () => {
    await open();
    await click(action('spotify', 'connect'));

    expect(field('clientId')?.value).toBe(ownClientId);
    expect(field('clientSecret')?.value).toBe('');
    expect(field('clientSecret')?.placeholder).toBe(words.secretKept);

    await click(submitButton());

    expect(http.PUT).not.toHaveBeenCalled();
    expect((http.POST.mock.calls[0] as [string, Call['init']])[1].params?.path).toMatchObject({ provider: 'spotify' });
    expect(dialog()).toBeNull();
  });

  it('asks for a new secret with a new client id', async () => {
    await open();
    await click(action('spotify', 'connect'));
    await type('clientId', 'new-client-0001');

    expect(submitButton()?.disabled).toBe(true);
  });

  it('guides the first setup: the numbered steps and the exact redirect address', async () => {
    spotifySignInDead = false;

    spotifyStored = {
      clientId: null,
      hasClientSecret: false,
      hasSharedApp: false,
    };

    await open();
    await click(action('spotify', 'connect'));

    const steps = [...(dialog()?.querySelectorAll('[data-slot="app-guide"] li') ?? [])];

    expect(steps).toHaveLength(5);
    expect(steps[0]?.querySelector('a')?.getAttribute('href')).toBe('https://developer.spotify.com/dashboard');

    expect(steps[2]?.querySelector('code')?.textContent)
      .toBe('https://bot.example/api/v1/integrations/spotify/callback');

    expect(steps[4]?.textContent).toContain('View client secret');
  });

  it('folds the setup steps of a saved app behind a button', async () => {
    await open();
    await click(action('spotify', 'connect'));

    expect(dialog()?.querySelector('[data-slot="app-guide"] li')).toBeNull();

    await click(document.querySelector('[data-action="toggle-guide"]'));

    expect(dialog()?.querySelectorAll('[data-slot="app-guide"] li')).toHaveLength(5);
  });

  it('saves a new app and goes on to the Spotify sign-in', async () => {
    await open();
    await click(action('spotify', 'connect'));
    await type('clientId', 'new-client-0001');
    await type('clientSecret', 's3cret');
    await click(submitButton());

    expect(http.PUT).toHaveBeenCalledWith(`${base}/spotify/credentials`, {
      params: { path: { channelId: 'c1', version: '1' } },
      body: { clientId: 'new-client-0001', clientSecret: 's3cret' },
    });

    expect(dialog()).toBeNull();
    expect(http.POST).toHaveBeenCalledTimes(1);
  });

  it('skips the form on a bot that already has a Spotify app for every channel', async () => {
    spotifySignInDead = false;

    spotifyStored = {
      clientId: null,
      hasClientSecret: false,
      hasSharedApp: true,
    };

    await open();
    await click(action('spotify', 'connect'));

    expect(dialog()).toBeNull();
    expect(http.POST).toHaveBeenCalledTimes(1);
  });
});

describe('Integrations live sync', () => {
  it('refreshes the list, the statuses and the Spotify app when the bot publishes an integrations change', () => {
    const keys = (configDomainKeys.integrations ?? []).map((build) => build('c1'));

    expect(keys).toContainEqual(integrationsKey('c1'));
    expect(keys).toContainEqual(spotifyCredentialsKey('c1'));
  });
});

describe('Integrations route', () => {
  it('resolves the sidebar entry to the Integrations page and not a scaffold', () => {
    const entry = settingsNav
      .flatMap((group) => group.entries)
      .find((item) => item.route === 'dashboard-settings-integrations');
    const record = dashboardSettingsRoutes.find(
      (route) => route.name === 'dashboard-settings-integrations',
    );

    expect(entry).toBeDefined();
    expect(record?.path).toBe('settings/integrations');

    expect(record?.meta).toEqual({
      navMode: 'settings',
      action: 'integration:read',
      titleKey: 'frame.nav.settingsPages.integrations',
    });

    expect(record?.component).toBeTypeOf('function');
  });
});
