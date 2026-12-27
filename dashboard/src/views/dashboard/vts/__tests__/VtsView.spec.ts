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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import obsEn from '../../obs/i18n/en.json';
import en from '../i18n/en.json';
import VtsView from '../VtsView.vue';

type Call = {
  method: string;
  path: string;
  body: unknown;
};

const calls: Call[] = [];
let connection: Record<string, unknown> = {};
let obsConnection: Record<string, unknown> = {};
let addressRefused: boolean = false;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      if (path.endsWith('/vts/connection'))
        return { data: { data: connection }, response: { status: 200, ok: true } };

      if (path.endsWith('/obs/connection'))
        return { data: { data: obsConnection }, response: { status: 200, ok: true } };

      return {
        data: {
          data: {
            models: [
              {
                id: 'm1',
                name: 'Hiyori',
                isLoaded: true,
              },
            ],
            hotkeys: [
              {
                id: 'h1',
                name: 'Wave',
                type: 'TriggerAnimation',
              },
            ],
            expressions: ['smile.exp3.json'],
          },
        },
        response: { status: 200, ok: true },
      };
    },
    PUT: async (path: string, init: { body?: unknown }) => {
      calls.push({
        method: 'PUT',
        path,
        body: init.body,
      });

      return addressRefused
        ? {
            error: {
              code: 'VTS_ADDRESS_NOT_PUBLIC',
              message: 'VTube Studio is not at a public address.',
            },
            response: { status: 400, ok: false },
          }
        : { data: { data: {} }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, init: { body?: unknown }) => {
      calls.push({
        method: 'POST',
        path,
        body: init.body,
      });

      return { data: { data: { ok: true } }, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

async function show(view: string): Promise<VueWrapper> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      {
        path: '/obs',
        name: 'dashboard-obs',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push(`/?view=${view}`);

  const queries = new QueryClient();

  mounted = mount(VtsView, {
    attachTo: document.body,
    global: { plugins: [[VueQueryPlugin, { queryClient: queries }], i18n, router, createPinia()] },
  });

  await flushPromises();

  return mounted;
}

beforeEach(() => {
  setActivePinia(createPinia());
  calls.length = 0;
  addressRefused = false;

  connection = {
    mode: 'direct',
    endpoint: 'ws://localhost:8001',
    hasPluginToken: true,
    hasBridgeToken: false,
    eventSubscriptionsMask: 255,
    eventKinds: [
      {
        name: 'General',
        bit: 1,
        onByDefault: true,
      },
      {
        name: 'Models',
        bit: 2,
        onByDefault: true,
      },
      {
        name: 'Hotkeys',
        bit: 4,
        onByDefault: false,
      },
    ],
    isEnabled: true,
    status: 'connected',
  };

  obsConnection = { legacyBridgeAddressInUse: false };

  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', obsEn);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('VtsView', () => {
  it('warns about the old OBS address only while a browser source still uses it', async () => {
    const quiet = await show('connection');

    expect(quiet.find('[data-obs-legacy-address]').exists()).toBe(false);

    mounted?.unmount();

    obsConnection = {
      legacyBridgeAddressInUse: true,
      legacyBridgeAddressAllowedUntil: '2027-02-19T00:00:00Z',
    };

    const warned = await show('connection');
    const notice = warned.get('[data-obs-legacy-address]');

    expect(notice.text()).toContain(obsEn.dashboard.obs.required.bridge.legacy.title);
    expect(notice.text()).toContain('2027');
    expect(notice.get('[data-obs-legacy-open]').attributes('href')).toBe('/obs');
  });

  it('saves the typed endpoint, mode and mask as one connection body', async () => {
    const view = await show('connection');

    await view.get('[data-vts-endpoint]').setValue('ws://other:8001');
    await view.get('[data-kind="Hotkeys"]').trigger('click');
    await view.get('[data-vts-save]').trigger('click');
    await flushPromises();

    const put = calls.find((call) => call.method === 'PUT');

    expect(put?.path).toBe('/api/v{version}/channels/{channelId}/vts/connection');

    expect(put?.body).toEqual({
      mode: 'direct',
      endpoint: 'ws://other:8001',
      eventSubscriptionsMask: 251,
      isEnabled: true,
    });
  });

  it('says why a saved address is not dialed and moves it to the bridge in one click', async () => {
    connection = {
      ...connection,
      endpoint: 'ws://192.168.1.20:8001',
      status: 'address_refused',
    };

    const view = await show('connection');
    const notice = view.get('[data-address-refused]');

    expect(notice.text()).toContain('VTube Studio');
    expect(notice.text()).toContain('ws://192.168.1.20:8001');
    expect(view.get('[data-vts-dot]').classes()).toContain('bad');

    await view.get('[data-use-bridge]').trigger('click');
    await flushPromises();

    expect(calls.find((call) => call.method === 'PUT')?.body).toEqual({
      mode: 'bridge',
      endpoint: 'ws://192.168.1.20:8001',
      eventSubscriptionsMask: 255,
      isEnabled: true,
    });
  });

  it('offers the bridge when the save itself is refused, and not before', async () => {
    addressRefused = true;

    const view = await show('connection');

    expect(view.find('[data-address-refused]').exists()).toBe(false);

    await view.get('[data-vts-endpoint]').setValue('ws://10.0.0.5:8001');
    await view.get('[data-vts-save]').trigger('click');
    await flushPromises();

    expect(view.get('[data-address-refused]').text()).toContain('ws://10.0.0.5:8001');

    addressRefused = false;
    await view.get('[data-use-bridge]').trigger('click');
    await flushPromises();

    expect(calls.filter((call) => call.method === 'PUT').at(-1)?.body).toMatchObject({
      mode: 'bridge',
      endpoint: 'ws://10.0.0.5:8001',
    });

    expect(view.find('[data-address-refused]').exists()).toBe(false);
  });

  it('shows the waiting state and starts the one-time approval', async () => {
    connection = {
      ...connection,
      hasPluginToken: false,
      status: 'unauthorized',
    };

    const view = await show('connection');

    expect(view.get('[data-vts-overall]').text()).toContain(en.dashboard.vts.status.unauthorized);
    expect(view.get('[data-vts-token-dot]').classes()).toContain('warn');

    // On a phone a long status ends in an ellipsis in its own share of the row, so the header buttons stay beside it.
    const overall = view.get('[data-vts-overall]');

    expect(overall.classes()).toContain('min-w-0');
    expect(overall.classes()).toContain('flex-1');
    expect(overall.get('[data-vts-overall-text]').classes()).toContain('truncate');

    await view.get('[data-vts-authorize]').trigger('click');
    await flushPromises();

    expect(calls.some((call) => call.path.endsWith('/vts/connection/authorize'))).toBe(true);
  });

  it('reads a working bridge link as approved, with no key on the bot side', async () => {
    connection = {
      ...connection,
      mode: 'bridge',
      status: 'connected',
      hasPluginToken: false,
    };

    const view = await show('connection');

    expect(view.get('[data-vts-token-dot]').classes()).toContain('ok');
  });

  it('does not read the inventory until VTube Studio is connected', async () => {
    connection = { ...connection, status: 'unauthorized' };
    await show('hotkeys');

    expect(calls.some((call) => call.path.endsWith('/vts/inventory'))).toBe(false);
  });

  it('loads the inventory once connected and keeps Trigger off until a hotkey is picked', async () => {
    const view = await show('hotkeys');

    expect(calls.some((call) => call.path.endsWith('/vts/inventory'))).toBe(true);
    expect(view.get('[data-vts-trigger]').attributes('disabled')).toBeDefined();
  });

  it('sends the expression file and active flag through the control route', async () => {
    const view = await show('expressions');
    const panel = view.findComponent({ name: 'VtsExpressionsPanel' });

    (panel.vm as unknown as { expression: string }).expression = 'smile.exp3.json';
    await flushPromises();
    await view.get('[data-vts-activate]').trigger('click');
    await flushPromises();

    const post = calls.find((call) => call.path.endsWith('/vts/control'));

    expect(post?.body).toEqual({
      requestType: 'ExpressionActivationRequest',
      payloadJson: JSON.stringify({ expressionFile: 'smile.exp3.json', active: true }),
    });
  });
});
