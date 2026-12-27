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

import { i18n } from '@/i18n';
import { keysOf, merge, oneOf } from '@/lib/array';
import { compareText } from '@/lib/order';

import en from '../i18n/en.json';
import { dashboardSettingsRoutes } from '../../settings/route';
import { dashboardSupportersRoute } from '../route';
import SupporterSourcesView from '../SupporterSourcesView.vue';
import SupportersView from '../SupportersView.vue';

type Sent = {
  method: string;
  path: string;
  body: unknown;
};

const sent: Sent[] = [];
const held = vi.hoisted(() => ({ keys: ['supporters:read', 'supporters:config:write'] }));

const reply = (data: unknown): unknown => ({
  data: { data },
  response: { status: 200, ok: true },
});

// What one test adds on top of the two sources every test has, and the tips the bot returns.
const extra: object[] = [];
const events: object[] = [];

const stored = [
  {
    sourceKey: 'kofi',
    connectionMode: 'webhook',
    hasSecret: true,
    isEnabled: true,
    status: 'idle',
    endpointUrl: 'https://bot.example/hooks/kofi/abc',
  },
  {
    sourceKey: 'streamlabs',
    connectionMode: 'socket',
    hasSecret: true,
    isEnabled: false,
    status: 'idle',
  },
];

const integrations = [
  {
    provider: 'patreon',
    connected: true,
    accountName: 'Streamer',
    connectionId: '01JABCDEFGHJKMNPQRSTVWXYZ0',
  },
];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => {
      if (path.includes('/supporters/connections'))
        return reply(merge(stored, extra));

      if (path.includes('/supporters/events'))
        return reply(events);

      return path.endsWith('/integrations/status')
        ? reply(integrations)
        : reply([]);
    },
    PUT: async (path: string, init?: { body?: unknown }): Promise<unknown> => {
      sent.push({
        method: 'PUT',
        path,
        body: init?.body,
      });

      return reply(null);
    },
    DELETE: async (path: string, init?: { params?: { path?: unknown } }): Promise<unknown> => {
      sent.push({
        method: 'DELETE',
        path,
        body: init?.params?.path,
      });

      return reply(null);
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/layout/UserName.vue', () => ({
  default: { template: '<span />' },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  sent.length = 0;
  extra.length = 0;
  events.length = 0;
  held.keys = ['supporters:read', 'supporters:config:write'];
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

type Page = typeof SupporterSourcesView | typeof SupportersView;

async function open(component: Page = SupporterSourcesView): Promise<void> {
  mounted = mount(component, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

function row(key: string): HTMLElement {
  return document.body.querySelector<HTMLElement>(`[data-source="${key}"]`) as HTMLElement;
}

async function openSource(key: string): Promise<void> {
  document.body.querySelector<HTMLElement>(`[data-source-action="${key}"]`)?.click();
  await flushPromises();
}

async function type(selector: string, value: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>(selector) as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input'));
  await flushPromises();
}

function saveButton(): HTMLButtonElement {
  return document.body.querySelector<HTMLButtonElement>('[data-form-action]') as HTMLButtonElement;
}

async function save(): Promise<void> {
  document.body.querySelector<HTMLFormElement>('form')?.dispatchEvent(new Event('submit'));
  await flushPromises();
}

describe('supporter sources list', () => {
  it('lists every source once with its own state', async () => {
    await open();

    expect(document.body.querySelectorAll('[data-source]')).toHaveLength(11);
    expect(row('kofi').textContent).toContain(en.dashboard.supporters.sources.state.connected);
    expect(row('streamlabs').textContent).toContain(en.dashboard.supporters.sources.state.paused);
    expect(row('pally').textContent).toContain(en.dashboard.supporters.sources.state.none);
  });

  it('lists the sources A to Z by the name shown', async () => {
    await open();

    const sources = en.dashboard.supporters.connections.sources;
    const keys = [...document.body.querySelectorAll('[data-source]')]
      .map((item) => oneOf(keysOf(sources), item.getAttribute('data-source') ?? undefined));
    const names = keys.map((key) =>
      key
        ? sources[key]
        : '');

    expect(keys).not.toContain(undefined);
    expect(names).toEqual([...names].sort((left, right) => compareText(left, right, 'en')));
  });

  it('puts no form and no secret box on the page itself', async () => {
    await open();

    expect(document.body.querySelector('form')).toBeNull();
    expect(document.body.querySelector('input')).toBeNull();
  });

  it('offers Set up for a new source and Manage for a stored one, both outline', async () => {
    await open();

    const fresh = document.body.querySelector<HTMLElement>('[data-source-action="pally"]');
    const known = document.body.querySelector<HTMLElement>('[data-source-action="kofi"]');

    expect(fresh?.textContent?.trim()).toBe(en.dashboard.supporters.sources.setUp);
    expect(known?.textContent?.trim()).toBe(en.dashboard.supporters.sources.manage);
    expect(fresh?.getAttribute('data-variant')).toBe('outline');
    expect(known?.getAttribute('data-variant')).toBe('outline');
  });

  it('removes a stored source after the confirm, and offers Remove on no source that is not set up', async () => {
    await open();

    expect(document.body.querySelector('[data-source-remove="patreon"]')).toBeNull();

    document.body.querySelector<HTMLElement>('[data-source-remove="kofi"]')?.click();
    await settle();

    expect(sent.filter((call) => call.method === 'DELETE')).toHaveLength(0);

    document.querySelector<HTMLElement>('[data-confirm-action]')?.click();
    await settle();

    const removed = sent.filter((call) => call.method === 'DELETE');

    expect(removed).toHaveLength(1);
    expect(removed[0]?.path).toBe('/api/v{version}/supporters/connections/{sourceKey}');
    expect(removed[0]?.body).toMatchObject({ sourceKey: 'kofi' });
  });

  it('shows no setup button to a person who cannot write the connections', async () => {
    held.keys = ['supporters:read'];
    await open();

    expect(document.body.querySelectorAll('[data-source]')).toHaveLength(11);
    expect(document.body.querySelector('[data-source-action]')).toBeNull();
  });
});

describe('supporter source dialog', () => {
  it('shows the delivery endpoint of a webhook source from the server', async () => {
    await open();
    await openSource('kofi');

    expect(document.body.querySelector<HTMLInputElement>('[data-field="endpointUrl"]')?.value).toBe(
      'https://bot.example/hooks/kofi/abc',
    );
  });

  it('keeps Save off until the secret is typed, then sends it with the provider mode', async () => {
    await open();
    await openSource('pally');

    expect(saveButton().disabled).toBe(true);

    await type('[data-field="authSecret"]', 's3cret-token');

    expect(saveButton().disabled).toBe(false);

    await save();

    expect(sent).toHaveLength(1);

    expect(sent[0]?.body).toEqual({
      sourceKey: 'pally',
      connectionMode: 'ws',
      authSecret: 's3cret-token',
      integrationConnectionId: null,
      isEnabled: true,
    });

    expect(document.body.textContent).not.toContain('s3cret-token');
  });

  it('says a secret is stored for a saved source and sends the new state of the switch only', async () => {
    await open();
    await openSource('streamlabs');

    expect(
      document.body.querySelector<HTMLInputElement>('[data-field="authSecret"]')?.placeholder,
    ).toBe(en.dashboard.supporters.connections.secretStored);

    expect(saveButton().disabled).toBe(true);

    document.body.querySelector<HTMLElement>('[role="switch"]')?.click();
    await flushPromises();
    await save();

    expect(sent[0]?.body).toEqual({
      sourceKey: 'streamlabs',
      connectionMode: 'socket',
      authSecret: null,
      integrationConnectionId: null,
      isEnabled: true,
    });
  });
});

const broken = (sourceKey: string, status: string) => ({
  sourceKey,
  connectionMode: 'webhook',
  hasSecret: false,
  isEnabled: true,
  status,
}) as const satisfies object;

const patreonInUse = (status: string) => ({
  ...broken('patreon', status),
  integrationConnectionId: '01JABCDEFGHJKMNPQRSTVWXYZ0',
}) as const satisfies object;

const tip = (sourceKey: string, more: object): object => ({
  id: sourceKey,
  sourceKey,
  kind: 'tip',
  supporterDisplayName: 'Viewer',
  isRecurring: false,
  receivedAt: '2026-12-01T10:00:00Z',
  ...more,
});

describe('a source the bot cannot reach', () => {
  it('says Not working and what to do, for both failed states', async () => {
    extra.push(broken('pally', 'error'), broken('donordrive', 'unread_error'));
    await open();

    for (const key of ['pally', 'donordrive']) {
      expect(row(key).textContent).toContain(en.dashboard.supporters.sources.state.broken);
      expect(row(key).textContent).toContain(en.dashboard.supporters.sources.brokenHint);
      expect(row(key).dataset.state).toBe('attention');
    }
  });
});

describe('the connected account of a stored source', () => {
  it('stays when only the switch changes', async () => {
    extra.push(patreonInUse('active'));
    await open();
    await openSource('patreon');

    expect(
      document.body.querySelector('[data-field="integrationConnectionId"]')?.textContent,
    ).toContain('Streamer');

    expect(saveButton().disabled).toBe(true);

    document.body.querySelector<HTMLElement>('[role="switch"]')?.click();
    await flushPromises();
    await save();

    expect(sent[0]?.body).toMatchObject({ integrationConnectionId: null, isEnabled: false });
  });

  it('is sent again by Save when the source is not working', async () => {
    extra.push(patreonInUse('error'));
    await open();
    await openSource('patreon');

    expect(saveButton().disabled).toBe(false);

    await save();

    expect(sent[0]?.body).toMatchObject({ integrationConnectionId: '01JABCDEFGHJKMNPQRSTVWXYZ0' });
  });
});

describe('the tips list', () => {
  it('names the service, the amount and the message of a tip', async () => {
    events.push(
      tip('kofi', {
        amountMinor: 500,
        currency: 'EUR',
        messageText: 'Great stream',
      }),
    );

    await open(SupportersView);

    expect(document.body.textContent).toContain('Tip · Ko-fi · €5.00');
    expect(document.body.textContent).toContain('Great stream');
  });

  it('shows an amount without a currency as a plain number', async () => {
    events.push(tip('donordrive', { amountMinor: 1250, currency: null }));
    await open(SupportersView);

    expect(document.body.textContent).toContain('Tip · DonorDrive · 12.50');
  });
});

describe('where the page lives', () => {
  it('serves the settings route with the sources page, not the supporters page', () => {
    const settings = dashboardSettingsRoutes.find(
      (entry) => entry.name === 'dashboard-settings-supporter-sources',
    );

    expect(settings?.component).toBeDefined();
    expect(settings?.component).not.toBe(dashboardSupportersRoute.component);
  });

  it('leaves the connection form off the supporters page', async () => {
    await open(SupportersView);

    expect(document.body.querySelector('[data-view="supporter-connections"]')).toBeNull();
    expect(document.body.querySelector('form')).toBeNull();
  });
});
