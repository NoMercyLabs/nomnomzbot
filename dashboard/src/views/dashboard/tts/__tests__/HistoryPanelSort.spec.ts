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
import { createPinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createI18n } from 'vue-i18n';

import en from '@/i18n/locales/en.json';

import HistoryPanel from '../HistoryPanel.vue';

const entries = [
  {
    id: 1,
    text: 'banana',
    voiceId: 'v',
    provider: 'p',
    requestedByUserId: '1',
    requestedByName: 'Zed',
    occurredAt: '2026-01-02T00:00:00Z',
  },
  {
    id: 2,
    text: 'apple',
    voiceId: 'v',
    provider: 'p',
    requestedByUserId: '2',
    requestedByName: 'Amy',
    occurredAt: '2026-01-03T00:00:00Z',
  },
  {
    id: 3,
    text: 'cherry',
    voiceId: 'v',
    provider: 'p',
    requestedByUserId: '3',
    requestedByName: 'Moe',
    occurredAt: '2026-01-01T00:00:00Z',
  },
];

vi.mock('@/api/tts', () => ({
  useTtsHistory: () => ({
    data: ref({ pages: [{ items: entries }] }),
    error: ref(null),
    isError: ref(false),
    isPending: ref(false),
    hasNextPage: ref(false),
    isFetchingNextPage: ref(false),
    refetch: vi.fn<() => void>(),
    fetchNextPage: vi.fn<() => void>(),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('../VoiceLabel.vue', () => ({ default: { template: '<span />' } }));

const i18n = createI18n({
  legacy: false,
  locale: 'en',
  messages: { en },
});

async function openWith(sort: string | null) {
  localStorage.clear();

  if (sort !== null) {
    localStorage.setItem('nnz.tts-history.sort', sort);
  }

  const wrapper = mount(HistoryPanel, { global: { plugins: [createPinia(), i18n] } });

  await flushPromises();

  return wrapper.findAll('[data-history-text]').map((row) => row.text());
}

describe('the TTS history sort', () => {
  beforeEach(() => localStorage.clear());

  it('opens with the newest entry first', async () => {
    expect(await openWith(null)).toEqual(['apple', 'banana', 'cherry']);
  });

  it('sorts by text from A to Z', async () => {
    expect(await openWith(JSON.stringify({ key: 'name', direction: 'asc' }))).toEqual(['apple', 'banana', 'cherry']);
  });

  it('sorts by text from Z to A', async () => {
    expect(await openWith(JSON.stringify({ key: 'name', direction: 'desc' }))).toEqual(['cherry', 'banana', 'apple']);
  });

  it('sorts by the person who asked', async () => {
    expect(await openWith(JSON.stringify({ key: 'requester', direction: 'asc' }))).toEqual(['apple', 'cherry', 'banana']);
  });

  it('shows the oldest first when the newest order is flipped', async () => {
    expect(await openWith(JSON.stringify({ key: 'created', direction: 'asc' }))).toEqual(['cherry', 'banana', 'apple']);
  });
});
