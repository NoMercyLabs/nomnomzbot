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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import RaidNowPanel from '../RaidNowPanel.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Call = {
  method: string;
  path: string;
  body?: unknown;
  query?: unknown;
};

const calls = vi.hoisted(() => [] as Call[]);
const searches = vi.hoisted(() => [] as unknown[]);
const searchPath = '/api/v{version}/channels/{channelId}/stream/channels';
const access = vi.hoisted(() => ({
  write: true,
  unknownLogin: false,
  cancelFails: false,
}));

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (
      path: string,
      init: { params: { query: { login: string } } },
    ): Promise<Answer> => {
      if (path === searchPath) {
        searches.push(init.params.query);

        return {
          data: {
            data: [
              {
                id: '777',
                login: 'friendly',
                displayName: 'Friendly',
                thumbnailUrl: null,
                gameName: 'Art',
                viewerCount: 42,
              },
              {
                id: '778',
                login: 'friendship',
                displayName: 'FriendShip',
                thumbnailUrl: null,
              },
            ],
          },
          response: { ok: true, status: 200 },
        };
      }

      calls.push({
        method: 'GET',
        path,
        query: init.params.query,
      });

      if (access.unknownLogin)
        return { error: {}, response: { ok: false, status: 404 } };

      return {
        data: {
          data: {
            id: '4242',
            login: init.params.query.login,
            displayName: 'Friend_Channel',
          },
        },
        response: { ok: true, status: 200 },
      };
    },
    POST: async (path: string, init: { body: unknown }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: init.body,
      });

      return { data: { data: {} }, response: { ok: true, status: 201 } };
    },
    DELETE: async (path: string): Promise<Answer> => {
      calls.push({ method: 'DELETE', path });

      return access.cancelFails
        ? { error: { detail: 'No raid' }, response: { ok: false, status: 400 } }
        : { response: { ok: true, status: 204 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: () => access.write }),
}));

const toasts = vi.hoisted(() => ({
  success: vi.fn<(text: string) => void>(),
  error: vi.fn<(text: string) => void>(),
}));

vi.mock('vue-sonner', () => ({ toast: toasts }));

const raidsPath = '/api/v{version}/channels/{channelId}/live-ops/raids';

let wrapper: VueWrapper | undefined;

async function open(): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  wrapper = mount(RaidNowPanel, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return wrapper;
}

async function search(page: VueWrapper, login: string): Promise<void> {
  await page.get('[data-raid-input]').setValue(login);
  await page.get('[data-raid-form]').trigger('submit');
  await flushPromises();
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  access.write = true;
  access.unknownLogin = false;
  access.cancelFails = false;
  calls.length = 0;
  searches.length = 0;
  vi.clearAllMocks();
});

afterEach(() => {
  wrapper?.unmount();
  document.body.innerHTML = '';
});

describe('RaidNowPanel', () => {
  it('looks the channel up, names it in the confirm and raids only after the confirm', async () => {
    const page = await open();

    await search(page, '  @friend  ');

    expect(calls).toHaveLength(1);
    expect(calls[0]).toMatchObject({ method: 'GET', query: { login: 'friend' } });
    expect(document.body.textContent).toContain('Raid Friend_Channel?');

    document.body.querySelector<HTMLElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(calls[1]).toEqual({
      method: 'POST',
      path: raidsPath,
      body: { targetTwitchBroadcasterId: '4242' },
    });

    expect(toasts.success).toHaveBeenCalledWith('The raid to Friend_Channel is counting down.');
    expect((page.get('[data-raid-input]').element as HTMLInputElement).value).toBe('');
  });

  it('sends nothing when the confirm is dismissed', async () => {
    const page = await open();

    await search(page, 'friend');
    document.body.querySelector<HTMLElement>('[data-confirm-cancel], [role="alertdialog"] button')?.click();
    await flushPromises();

    expect(calls.filter((call) => call.method === 'POST')).toEqual([]);
  });

  it('says so when Twitch has no such channel and opens no confirm', async () => {
    access.unknownLogin = true;
    const page = await open();

    await search(page, 'nobody');

    expect(page.get('[data-raid-missing]').text()).toBe('Twitch has no channel named "nobody".');
    expect(document.body.querySelector('[data-confirm-action]')).toBeNull();
  });

  it('cancels a raid that has not begun', async () => {
    const page = await open();

    await page.get('[data-raid-cancel]').trigger('click');
    await flushPromises();

    expect(calls).toEqual([{ method: 'DELETE', path: raidsPath }]);
    expect(toasts.success).toHaveBeenCalledWith('The raid is canceled.');
  });

  it('tells the streamer why the raid could not be canceled', async () => {
    access.cancelFails = true;
    const page = await open();

    await page.get('[data-raid-cancel]').trigger('click');
    await flushPromises();

    expect(toasts.error).toHaveBeenCalledWith(
      'The raid could not be canceled.',
      expect.objectContaining({ description: expect.stringContaining('No raid') }),
    );
  });

  // Stoney, 2026-11-24, on the Raid a channel box: "no autocomplete".
  it('suggests Twitch channels while typing and raids the picked one after the confirm', async () => {
    const page = await open();

    await page.get('[data-raid-input]').setValue('friend');
    await new Promise((done) => setTimeout(done, 400));
    await flushPromises();

    // Twitch refuses a raid to a channel that is not live, so only live ones are asked for.
    expect(searches).toEqual([{
      query: 'friend',
      live: true,
      take: 12,
    }]);

    const options = Array.from(document.body.querySelectorAll<HTMLElement>('[data-raid-option]'));

    expect(options).toHaveLength(2);
    expect(options[0]!.textContent).toMatch(/Friendly\s*Art\s*42 viewers/u);
    expect(options[1]!.textContent).toContain('FriendShip');

    options[1]!.click();
    await flushPromises();

    expect(document.body.textContent).toContain('Raid FriendShip?');
    expect(calls).toEqual([]);

    document.body.querySelector<HTMLElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(calls).toEqual([
      {
        method: 'POST',
        path: raidsPath,
        body: { targetTwitchBroadcasterId: '778' },
      },
    ]);
  });

  it('shows nothing without the raid right', async () => {
    access.write = false;
    const page = await open();

    expect(page.find('[data-view="raid-now"]').exists()).toBe(false);
  });
});
