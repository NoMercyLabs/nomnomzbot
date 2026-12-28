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
import { toast } from 'vue-sonner';

import type { SharedRestriction } from '@/api/sharedRestrictions';
import { i18n } from '@/i18n';

import { accessPath } from '../../__tests__/heldKeys';
import FederationView from '../FederationView.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const listPath = '/api/v{version}/channels/{channelId}/moderation/shared-restrictions';
const removed: string[] = [];
let restricted: SharedRestriction[] = [];
let held: string[] = [];
let refuses = false;

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      if (path === accessPath)
        return ok({ heldActionKeys: held });

      if (path !== listPath)
        return ok([]);

      return {
        data: {
          data: restricted,
          total: restricted.length,
          hasMore: false,
        },
        response: { status: 200, ok: true },
      };
    },
    DELETE: async (
      _path: string,
      options: { params: { path: { userId: string } } },
    ): Promise<Answer> => {
      const { userId } = options.params.path;

      removed.push(userId);

      if (refuses)
        return { error: { detail: 'Twitch said no.' }, response: { status: 502, ok: false } };

      restricted = restricted.filter((row) => row.twitchUserId !== userId);

      return { response: { status: 204, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('vue-sonner', () => ({
  toast: { success: vi.fn<() => void>(), error: vi.fn<() => void>() },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  removed.length = 0;
  refuses = false;
  held = ['moderation:suspicioususer:read', 'moderation:suspicioususer:write'];

  restricted = [
    {
      twitchUserId: '900100201',
      displayName: 'follow_offer_77',
      requestedBy: 'daisy_plays',
      requestedAt: new Date(Date.now() - 2 * 3_600_000).toISOString(),
    },
    { twitchUserId: '900100202' },
  ];

  vi.mocked(toast.success).mockClear();
  vi.mocked(toast.error).mockClear();
  i18n.global.mergeLocaleMessage('en', en);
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

async function open(): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(FederationView, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const find = (selector: string): HTMLElement | null =>
  document.body.querySelector<HTMLElement>(selector);
const textOf = (selector: string): string => find(selector)?.textContent ?? '';
const liftButton = (userId: string): HTMLElement | null =>
  find(`[data-restriction-lift="${userId}"]`);

async function lift(userId: string): Promise<void> {
  liftButton(userId)?.click();
  await settle();
}

describe('Accounts restricted by shared lists', () => {
  it('names each account, who asked and when, and says when the list is deleted', async () => {
    await open();

    const known = textOf('[data-restriction="900100201"]');
    const unknown = textOf('[data-restriction="900100202"]');

    expect(known).toContain('follow_offer_77');
    expect(known).toContain('Asked by daisy_plays, 2 hours ago');
    expect(unknown).toContain('900100202');
    expect(unknown).toContain('From a list that is deleted');
  });

  it('lifts one account, says what it did and leaves the others', async () => {
    await open();
    await lift('900100201');

    expect(removed).toEqual(['900100201']);
    expect(find('[data-restriction="900100201"]')).toBeNull();
    expect(find('[data-restriction="900100202"]')).not.toBeNull();

    expect(vi.mocked(toast.success).mock.calls).toEqual([
      ['follow_offer_77 can chat again. Shared lists will not restrict this account here.'],
    ]);
  });

  it('keeps the row and says why when Twitch refuses', async () => {
    refuses = true;
    await open();
    await lift('900100201');

    expect(find('[data-restriction="900100201"]')).not.toBeNull();
    expect(vi.mocked(toast.success).mock.calls).toEqual([]);

    expect(vi.mocked(toast.error).mock.calls[0]?.[0]).toBe(
      'The restriction on follow_offer_77 could not be lifted.',
    );

    expect(vi.mocked(toast.error).mock.calls[0]?.[1]?.description).toContain('Twitch said no.');
  });

  it('shows the list without a button to a person who may only read it', async () => {
    held = ['moderation:suspicioususer:read'];
    await open();

    expect(find('[data-restriction="900100201"]')).not.toBeNull();
    expect(liftButton('900100201')).toBeNull();
  });

  it('says that no account is restricted when the list is empty', async () => {
    restricted = [];
    await open();

    expect(textOf('[data-view="shared-restrictions"]')).toContain(
      'No account is restricted by a shared list.',
    );
  });

  it('shows no panel to a person without the read right', async () => {
    held = [];
    await open();

    expect(find('[data-view="shared-restrictions"]')).toBeNull();
  });
});
