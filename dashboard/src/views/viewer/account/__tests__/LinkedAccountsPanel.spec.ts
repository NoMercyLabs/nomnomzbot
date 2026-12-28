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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import type { LinkedIdentity } from '@/api/viewerAccount';
import { i18n } from '@/i18n';

import LinkedAccountsPanel from '../LinkedAccountsPanel.vue';

const identity = (provider: string, linkedAt: string): LinkedIdentity => ({
  id: `${provider}-row`,
  provider,
  providerUserId: `${provider}-1`,
  providerUsername: `${provider}_user`,
  providerDisplayName: `${provider}_name`,
  isPrimary: false,
  linkedAt,
});

const feed = vi.hoisted(() => ({ rows: [] as unknown[] }));

vi.mock('@/api/viewerAccount', () => ({
  useMyIdentities: () => ({
    data: ref(feed.rows),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
    refetch: vi.fn<() => void>(),
  }),
  useUnlinkIdentity: () => ({ mutate: vi.fn<() => void>(), isPending: ref(false) }),
  useSetPrimaryIdentity: () => ({ mutate: vi.fn<() => void>(), isPending: ref(false) }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();

  feed.rows = [
    identity('twitch', '2026-03-04T10:00:00Z'),
    identity('kick', '2026-05-01T10:00:00Z'),
    identity('youtube', '2026-01-02T10:00:00Z'),
  ];
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

async function open(): Promise<VueWrapper> {
  mounted = mount(LinkedAccountsPanel, {
    global: {
      plugins: [i18n],
      stubs: { LinkAccountActions: true },
    },
  });

  await flushPromises();

  return mounted;
}

function names(wrapper: VueWrapper): string[] {
  return wrapper.findAll('[data-viewer-account-row]').map((row) =>
    row.text().match(/(twitch|kick|youtube)_name/)?.[0] ?? '');
}

describe('LinkedAccountsPanel sort', () => {
  it('opens A to Z by provider name and flips to Z to A', async () => {
    const wrapper = await open();

    expect(names(wrapper)).toEqual(['kick_name', 'twitch_name', 'youtube_name']);

    await wrapper.get('[data-list-sort-flip]').trigger('click');

    expect(names(wrapper)).toEqual(['youtube_name', 'twitch_name', 'kick_name']);
  });

  it('shows the most recently linked first under Newest', async () => {
    const wrapper = await open();
    const newest = wrapper.findAll('[data-list-sort] button')
      .find((button) => button.text() === i18n.global.t('listSort.keys.created'));

    await newest!.trigger('click');

    expect(names(wrapper)).toEqual(['kick_name', 'twitch_name', 'youtube_name']);

    await wrapper.get('[data-list-sort-flip]').trigger('click');

    expect(names(wrapper)).toEqual(['youtube_name', 'twitch_name', 'kick_name']);
  });
});
