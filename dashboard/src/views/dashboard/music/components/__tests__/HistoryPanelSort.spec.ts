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

import { flushPromises, mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createI18n } from 'vue-i18n';

import en from '@/i18n/locales/en.json';

import HistoryPanel from '../HistoryPanel.vue';

const songs = [
  { trackName: 'Banana', artist: 'x', requesterId: '1', requesterName: 'Zed', requestedAt: '2026-01-02T00:00:00Z' },
  { trackName: 'Apple', artist: 'x', requesterId: '2', requesterName: 'Amy', requestedAt: '2026-01-03T00:00:00Z' },
  { trackName: 'Cherry', artist: 'x', requesterId: '3', requesterName: 'Moe', requestedAt: '2026-01-01T00:00:00Z' },
];

vi.mock('@/api/music', () => ({
  useMusicHistory: () => ({
    data: ref(songs),
    isError: ref(false),
    isPending: ref(false),
    refetch: vi.fn(),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } });

async function openWith(sort: string | null) {
  localStorage.clear();

  if (sort !== null)
    localStorage.setItem('nnz.music-history.sort', sort);

  const wrapper = mount(HistoryPanel, { global: { plugins: [i18n] } });

  await flushPromises();

  return wrapper.findAll('[data-history-item]').map((row) => row.text());
}

function titles(rows: string[]): string[] {
  return rows.map((row) => row.split(/\s/)[0] ?? '');
}

describe('the music history sort', () => {
  beforeEach(() => localStorage.clear());

  it('opens with the newest request first', async () => {
    expect(titles(await openWith(null))).toEqual(['Apple', 'Banana', 'Cherry']);
  });

  it('sorts by track from A to Z', async () => {
    expect(titles(await openWith(JSON.stringify({ key: 'name', direction: 'asc' })))).toEqual(['Apple', 'Banana', 'Cherry']);
  });

  it('sorts by track from Z to A', async () => {
    expect(titles(await openWith(JSON.stringify({ key: 'name', direction: 'desc' })))).toEqual(['Cherry', 'Banana', 'Apple']);
  });

  it('sorts by the person who asked', async () => {
    expect(titles(await openWith(JSON.stringify({ key: 'requester', direction: 'asc' })))).toEqual(['Apple', 'Cherry', 'Banana']);
  });

  it('shows the oldest first when the newest order is flipped', async () => {
    expect(titles(await openWith(JSON.stringify({ key: 'created', direction: 'asc' })))).toEqual(['Cherry', 'Banana', 'Apple']);
  });
});
