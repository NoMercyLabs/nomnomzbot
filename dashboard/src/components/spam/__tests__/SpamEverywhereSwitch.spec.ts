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
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { toast } from 'vue-sonner';

import { i18n } from '@/i18n';

import SpamEverywhereSwitch from '../SpamEverywhereSwitch.vue';

type Reply = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string) => Promise<Reply>>(),
  PUT: vi.fn<(path: string, request: { body?: unknown }) => Promise<Reply>>(),
}));

vi.mock('@/api/client', () => ({ client: http }));
vi.mock('vue-sonner', () => ({ toast: { error: vi.fn<(message: string) => void>() } }));

const path = '/api/v{version}/users/me/own-name-spam-removal';
const key = ['users', 'me', 'own-name-spam-removal'];
const ok = { status: 200, ok: true } as const;

async function open() {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const pinia = createPinia();

  setActivePinia(pinia);

  const wrapper = mount(SpamEverywhereSwitch, {
    global: { plugins: [i18n, pinia, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return { wrapper, queries };
}

beforeEach(() => {
  http.GET.mockReset();
  http.PUT.mockReset();
  http.GET.mockResolvedValue({ data: { data: { enabled: false } }, response: ok });
  http.PUT.mockResolvedValue({ data: { data: { enabled: true } }, response: ok });
});

describe('Spam removal in every moderated channel', () => {
  it('shows the signed-in moderator\'s own choice and says the bot never writes there', async () => {
    const { wrapper } = await open();

    expect(http.GET.mock.calls[0]?.[0]).toBe(path);
    expect(wrapper.text()).toContain('Remove spam in my name in every channel I moderate');
    expect(wrapper.text()).toContain('It never writes in their chat');
    expect(wrapper.find('[data-spam-everywhere]').attributes('aria-checked')).toBe('false');

    wrapper.unmount();
  });

  it('saves at once, reads every channel inbox again and keeps the saved value after a refusal', async () => {
    const { wrapper, queries } = await open();
    const inbox = ['channels', 'other', 'action-required'];

    queries.setQueryData(inbox, []);
    await wrapper.find('[data-spam-everywhere]').trigger('click');
    await flushPromises();

    expect(http.PUT)
      .toHaveBeenCalledWith(path, expect.objectContaining({ body: { enabled: true } }));

    expect(queries.getQueryData(key)).toEqual({ enabled: true });
    expect(queries.getQueryState(inbox)?.isInvalidated).toBe(true);

    http.PUT.mockResolvedValue({
      error: { detail: 'A support session cannot turn on actions in someone else\'s name.' },
      response: { status: 403, ok: false },
    });

    await wrapper.find('[data-spam-everywhere]').trigger('click');
    await flushPromises();

    expect(queries.getQueryData(key)).toEqual({ enabled: true });

    await vi.waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        'Not saved: Save spam removal in every channel you moderate',
        expect.objectContaining({ description: expect.stringContaining('A support session') }),
      ),
    );

    expect(toast.error).toHaveBeenCalledTimes(1);

    wrapper.unmount();
  });
});
