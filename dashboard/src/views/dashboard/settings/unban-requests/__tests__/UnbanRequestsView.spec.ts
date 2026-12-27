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
import UnbanRequestsView from '../UnbanRequestsView.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Resolve = {
  id: string;
  body: {
    approve: boolean;
    confirm?: boolean;
    note?: string;
  };
};

const resolved = vi.hoisted(() => [] as Resolve[]);
const access = vi.hoisted(() => ({ resolve: true }));
const store = vi.hoisted(() => ({ requests: [] as Record<string, unknown>[] }));

const request = (id: string, userName: string, text: string): Record<string, unknown> => ({
  id,
  userId: `u-${id}`,
  userLogin: userName.toLowerCase(),
  userName,
  text,
  status: 'pending',
  createdAt: '2026-11-18T10:00:00Z',
});

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (): Promise<Answer> => ({
      data: { data: store.requests },
      response: { ok: true, status: 200 },
    }),
    POST: async (
      _path: string,
      init: { params: { path: { unbanRequestId: string } }; body: Resolve['body'] },
    ): Promise<Answer> => {
      resolved.push({ id: init.params.path.unbanRequestId, body: init.body });
      store.requests = store.requests.filter((row) => row.id !== init.params.path.unbanRequestId);

      return { data: { data: {} }, response: { ok: true, status: 200 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: (key: string) => key !== 'moderation:unbanrequest:resolve' || access.resolve }),
}));

let queryClient: QueryClient;
let mounted: VueWrapper | undefined;

async function mountView(): Promise<VueWrapper> {
  i18n.global.mergeLocaleMessage('en', en);
  queryClient = new QueryClient();

  const wrapper = mount(UnbanRequestsView, {
    attachTo: document.body,
    global: {
      plugins: [createPinia(), [VueQueryPlugin, { queryClient }], i18n],
      stubs: { SettingsPageFrame: { template: '<div><slot /></div>' } },
    },
  });

  mounted = wrapper;
  await flushPromises();

  return wrapper;
}

// The question opens in a portal, outside the page.
async function confirm(): Promise<void> {
  document.body.querySelector<HTMLElement>('[data-confirm-action]')!.click();
  await flushPromises();
}

beforeEach(() => {
  resolved.length = 0;
  access.resolve = true;
  store.requests = [request('r1', 'Meeper', 'I am sorry'), request('r2', 'Spammer', 'unban me')];
});

afterEach(() => {
  mounted?.unmount();
  mounted = undefined;
  document.body.innerHTML = '';
});

describe('the unban requests page', () => {
  it('lists every pending request with what the person wrote', async () => {
    const wrapper = await mountView();

    expect(wrapper.findAll('[data-request]').map((row) => row.attributes('data-request'))).toEqual(['r1', 'r2']);
    expect(wrapper.text()).toContain('I am sorry');
  });

  it('puts the reason box before Approve and Deny, so Tab reaches it first', async () => {
    const wrapper = await mountView();
    const controls = wrapper
      .find('[data-slot="summary-row-trailing"]')
      .findAll('input, button')
      .map((control) =>
        control.element.tagName);

    expect(controls).toEqual([
      'INPUT',
      'BUTTON',
      'BUTTON',
    ]);
  });

  it('keeps a typed reason with its own request when the list refreshes', async () => {
    const wrapper = await mountView();
    const reasonOf = (id: string): string =>
      wrapper.find<HTMLInputElement>(`[data-request-reason="${id}"]`).element.value;

    await wrapper.find('[data-request-reason="r2"]').setValue('Spam again.');

    // A new request arrives above the one being answered, so its row moves down.
    store.requests = [
      request('r1', 'Meeper', 'I am sorry'),
      request('r0', 'Newcomer', 'please'),
      request('r2', 'Spammer', 'unban me'),
    ];

    await queryClient.invalidateQueries();
    await flushPromises();

    expect(reasonOf('r0')).toBe('');
    expect(reasonOf('r2')).toBe('Spam again.');
  });

  it('denies only after the question is confirmed, and the request leaves the list', async () => {
    const wrapper = await mountView();

    await wrapper.find('[data-request-deny="r2"]').trigger('click');
    await flushPromises();

    expect(resolved).toEqual([]);

    await confirm();

    expect(resolved).toEqual([{ id: 'r2', body: { approve: false } }]);
    expect(wrapper.findAll('[data-request]').map((row) => row.attributes('data-request'))).toEqual(['r1']);
  });

  it('approves only after the question is confirmed, and sends that confirm', async () => {
    const wrapper = await mountView();

    await wrapper.find('[data-request-approve="r1"]').trigger('click');
    await flushPromises();

    expect(resolved).toEqual([]);

    await confirm();

    expect(resolved).toEqual([{ id: 'r1', body: { approve: true, confirm: true } }]);
  });

  it('sends the typed reason with a deny', async () => {
    const wrapper = await mountView();

    await wrapper.find('[data-request-reason="r2"]').setValue('  Spam again.  ');
    await wrapper.find('[data-request-deny="r2"]').trigger('click');
    await flushPromises();
    await confirm();

    expect(resolved).toEqual([{ id: 'r2', body: { approve: false, note: 'Spam again.' } }]);
  });

  it('sends the typed reason with an approve', async () => {
    const wrapper = await mountView();

    await wrapper.find('[data-request-reason="r1"]').setValue('Welcome back.');
    await wrapper.find('[data-request-approve="r1"]').trigger('click');
    await flushPromises();
    await confirm();

    expect(resolved).toEqual([
      {
        id: 'r1',
        body: {
          approve: true,
          confirm: true,
          note: 'Welcome back.',
        },
      },
    ]);
  });

  it('shows no resolve buttons to a person who may only read', async () => {
    access.resolve = false;
    const wrapper = await mountView();

    expect(wrapper.find('[data-request-approve]').exists()).toBe(false);
    expect(wrapper.find('[data-request-deny]').exists()).toBe(false);
    expect(wrapper.find('[data-request-reason]').exists()).toBe(false);
  });
});
