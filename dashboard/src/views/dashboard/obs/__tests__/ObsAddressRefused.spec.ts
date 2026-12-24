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
import { ref } from 'vue';

import type { ObsConnection } from '@/api/obs';
import { i18n } from '@/i18n';

import ObsConnectionBar from '../components/ObsConnectionBar.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

const bodies: unknown[] = [];
let mayEdit: boolean = true;
let saveRefused: boolean = false;

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: (): boolean => mayEdit }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    PUT: async (_path: string, init: { body?: unknown }) => {
      bodies.push(init.body);

      return saveRefused
        ? {
            error: { code: 'OBS_ADDRESS_NOT_PUBLIC', message: 'OBS is not at a public address.' },
            response: { status: 400, ok: false },
          }
        : { data: { data: {} }, response: { status: 200, ok: true } };
    },
  },
}));

const refusedLink: ObsConnection = {
  mode: 'direct',
  host: '192.168.1.20',
  port: 4455,
  hasPassword: true,
  hasBridgeToken: false,
  legacyBridgeAddressInUse: false,
  eventSubscriptionsMask: 5,
  isEnabled: true,
  lastError: 'OBS is not at a public address. This bot connects to public addresses only. Use the bridge instead.',
  lastConnectedAt: null,
  eventKinds: [],
};

let mounted: VueWrapper | null = null;

function show(connection: ObsConnection): VueWrapper {
  mounted = mount(ObsConnectionBar, {
    attachTo: document.body,
    global: { plugins: [[VueQueryPlugin, { queryClient: new QueryClient() }], i18n] },
    props: {
      connection,
      bridge: null,
      unreachable: true,
      panelState: 'ready',
    },
  });

  return mounted;
}

beforeEach(() => {
  bodies.length = 0;
  mayEdit = true;
  saveRefused = false;
  i18n.global.locale.value = 'en';
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('nl', nl);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  i18n.global.locale.value = 'en';
});

describe('an OBS address the hosted bot does not dial', () => {
  it('says why in the page language, without the server English or the OBS setup steps', () => {
    i18n.global.locale.value = 'nl';

    const view = show(refusedLink);
    const notice = view.get('[data-address-refused]');

    expect(notice.text()).toContain('OBS');
    expect(notice.text()).toContain('192.168.1.20:4455');
    expect(view.text()).not.toContain('This bot connects to public addresses only');
    expect(view.find('[data-guide]').exists()).toBe(false);
  });

  it('moves the saved link to the bridge in one click and keeps its other settings', async () => {
    const view = show(refusedLink);

    await view.get('[data-use-bridge]').trigger('click');
    await flushPromises();

    expect(bodies).toEqual([
      {
        mode: 'bridge',
        host: '192.168.1.20',
        port: 4455,
        password: null,
        eventSubscriptionsMask: 5,
        isEnabled: true,
      },
    ]);
  });

  it('gives the reason but no button to a person who may not change the link', () => {
    mayEdit = false;

    const view = show(refusedLink);

    expect(view.find('[data-address-refused]').exists()).toBe(true);
    expect(view.find('[data-use-bridge]').exists()).toBe(false);
  });

  it('stays away for any other error, for the bridge and for a link that is off', () => {
    const others: ObsConnection[] = [
      { ...refusedLink, lastError: 'Connection refused' },
      { ...refusedLink, mode: 'bridge' },
      { ...refusedLink, isEnabled: false },
    ];

    const shown = others.map((connection) => {
      const found = show(connection).find('[data-address-refused]').exists();

      mounted?.unmount();

      return found;
    });

    expect(shown).toEqual([false, false, false]);
  });

  it('offers the bridge inside the dialog when the save itself is refused', async () => {
    saveRefused = true;

    const view = show({
      ...refusedLink,
      isEnabled: false,
      lastError: null,
    });

    await view.get('[data-obs-edit-connection]').trigger('click');
    await flushPromises();

    const dialog = (selector: string): HTMLElement | null =>
      document.querySelector<HTMLElement>(`[role="dialog"] ${selector}`);

    dialog('[data-obs-enabled] [role="switch"]')?.click();
    await flushPromises();
    dialog('[data-form-action]')?.click();
    await flushPromises();

    expect(dialog('[data-address-refused]')?.textContent).toContain('192.168.1.20:4455');

    saveRefused = false;
    dialog('[data-use-bridge]')?.click();
    await flushPromises();

    expect(bodies).toHaveLength(2);

    expect(bodies[1]).toMatchObject({
      mode: 'bridge',
      host: '192.168.1.20',
      isEnabled: true,
    });

    expect(document.querySelector('[role="dialog"]')).toBeNull();
  });
});
