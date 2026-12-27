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
import { defineComponent, h, ref } from 'vue';

import { useObsConnection, type ObsConnection } from '@/api/obs';
import { i18n } from '@/i18n';

import ObsConnectionForm from '../components/ObsConnectionForm.vue';
import en from '../i18n/en.json';
import { useObsBridgeAddress } from '../useObsBridgeAddress';

type Put = { path: string; body: unknown };

const puts: Put[] = [];

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: answer(path) },
      response: { status: 200, ok: true },
    }),
    PUT: async (path: string, init: { body?: unknown }) => {
      puts.push({ path, body: init.body });

      return { data: { data: {} }, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
// The server makes the bridge link when its address is first read, and the saved route turns with it.
let bridgeMade = false;

function answer(path: string): object | null {
  if (path.endsWith('/obs/bridge/setup')) {
    bridgeMade = true;

    return {
      isRevealed: true,
      bridgeUrl: 'https://example.test/bridge?token=fake',
    };
  }

  if (path.endsWith('/obs/connection')) {
    const route = bridgeMade
      ? 'bridge'
      : 'direct';

    return savedConnection(false, route);
  }

  return null;
}

function savedConnection(hasPassword: boolean, mode: string): ObsConnection {
  return {
    mode,
    host: 'localhost',
    port: 4455,
    hasPassword,
    hasBridgeToken: false,
    legacyBridgeAddressInUse: false,
    eventSubscriptionsMask: 5,
    isEnabled: true,
    lastError: 'Connection refused',
    lastConnectedAt: '2026-10-18T10:00:00Z',
    eventKinds: [
      {
        name: 'General',
        bit: 1,
        onByDefault: true,
      },
      {
        name: 'Scenes',
        bit: 4,
        onByDefault: true,
      },
      {
        name: 'Inputs',
        bit: 8,
        onByDefault: true,
      },
    ],
  };
}

beforeEach(() => {
  puts.length = 0;
  bridgeMade = false;
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

// The form is a dialog, so it renders in a portal on the body: the tests read the page, not the wrapper.
const field = (selector: string): HTMLElement => {
  const found = document.querySelector<HTMLElement>(`[role="dialog"] ${selector}`);

  if (!found)
    throw new Error(`no ${selector} in the dialog`);

  return found;
};

async function click(selector: string): Promise<void> {
  field(selector).click();
  await flushPromises();
}

async function type(selector: string, value: string): Promise<void> {
  const input = field(selector) as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input'));
  await flushPromises();
}

async function show(hasPassword: boolean): Promise<VueWrapper> {
  mounted = mount(ObsConnectionForm, {
    attachTo: document.body,
    global: { plugins: [[VueQueryPlugin, { queryClient: new QueryClient() }], i18n] },
    props: {
      open: true,
      connection: savedConnection(hasPassword, 'direct'),
    },
  });

  await flushPromises();

  return mounted;
}

// The page as the streamer has it: the saved link from its query, and a button that reads the address.
const AddressPage = defineComponent({
  setup() {
    const channelId = ref<string>('c1');
    const connection = useObsConnection(channelId);
    const address = useObsBridgeAddress(channelId);

    return () => [
      h('button', { 'data-read-address': '', onClick: () => address.resolve() }),
      h(ObsConnectionForm, { open: true, connection: connection.data.value }),
    ];
  },
});

async function showWithAddressRead(): Promise<VueWrapper> {
  mounted = mount(AddressPage, {
    attachTo: document.body,
    global: { plugins: [[VueQueryPlugin, { queryClient: new QueryClient() }], i18n] },
  });

  await flushPromises();

  return mounted;
}

describe('ObsConnectionForm', () => {
  it('saves the typed password and the event mask, then closes the dialog', async () => {
    const view = await show(false);

    await type('[data-obs-password]', 's3cret');
    await click('[data-kind="Inputs"]');
    await click('[data-form-action]');

    expect(puts).toHaveLength(1);
    expect(puts[0]?.path).toBe('/api/v{version}/channels/{channelId}/obs/connection');

    expect(puts[0]?.body).toEqual({
      mode: 'direct',
      host: 'localhost',
      port: 4455,
      password: 's3cret',
      eventSubscriptionsMask: 13,
      isEnabled: true,
    });

    expect(view.emitted('update:open')).toEqual([[false]]);
  });

  it('shows the last error and last connection, and saves the switch state', async () => {
    await show(false);

    expect(field('[data-obs-last-error]').textContent).toContain('Connection refused');
    expect(field('[data-obs-last-connected] time')).not.toBeNull();

    await click('[data-obs-enabled] [role="switch"]');
    await click('[data-form-action]');

    const sent = puts[0]?.body as Record<string, unknown> | undefined;

    expect(sent?.isEnabled).toBe(false);
  });

  it('keeps a stored password by sending null and never shows it', async () => {
    await show(true);
    const password = field('[data-obs-password]') as HTMLInputElement;

    expect(password.value).toBe('');
    expect(password.type).toBe('password');
    expect(field('[data-obs-password-kept]').textContent).toContain(en.dashboard.obs.connectionForm.passwordKept);

    await click('[data-form-action]');

    const sent = puts[0]?.body as Record<string, unknown> | undefined;

    expect(sent?.password).toBeNull();
  });

  it('sends an empty string when the stored password is cleared on purpose', async () => {
    await show(true);

    await click('[data-obs-password-clear]');
    await click('[data-form-action]');

    const sent = puts[0]?.body as Record<string, unknown> | undefined;

    expect(sent?.password).toBe('');
  });

  it('switches an existing link to the bridge from the route choice', async () => {
    await show(false);

    const choices = field('[data-obs-route]').querySelectorAll<HTMLButtonElement>('[data-segment]');

    choices[1]?.click();
    await flushPromises();
    await click('[data-form-action]');

    const sent = puts[0]?.body as Record<string, unknown> | undefined;

    expect(sent?.mode).toBe('bridge');
  });

  it('hides host and port on the bridge route and keeps their values', async () => {
    await show(false);

    const choices = field('[data-obs-route]').querySelectorAll<HTMLButtonElement>('[data-segment]');
    const saved = (field('[data-obs-host]') as HTMLInputElement).value;

    choices[1]?.click();
    await flushPromises();

    expect(document.querySelector('[data-obs-host]')).toBeNull();
    expect(document.querySelector('[data-obs-port]')).toBeNull();

    choices[0]?.click();
    await flushPromises();

    expect((field('[data-obs-host]') as HTMLInputElement).value).toBe(saved);
  });

  it('keeps the bridge route on a save made after the address was copied', async () => {
    const view = await showWithAddressRead();

    await view.find('[data-read-address]').trigger('click');
    await flushPromises();
    await click('[data-form-action]');

    const sent = puts[0]?.body as Record<string, unknown> | undefined;

    expect(sent?.mode).toBe('bridge');
  });
});
