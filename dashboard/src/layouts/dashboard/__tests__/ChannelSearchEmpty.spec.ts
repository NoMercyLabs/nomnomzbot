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

import { mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, ref } from 'vue';

import { i18n } from '@/i18n';

import ChannelSearchEmpty from '../ChannelSearchEmpty.vue';

const search = vi.hoisted(() => ({
  pending: { value: false },
  failed: { value: false },
  retry: vi.fn<() => void>(),
}));

vi.mock('@/components/ui/command', () => ({
  CommandEmpty: defineComponent({ template: '<div data-slot="command-empty"><slot /></div>' }),
}));

vi.mock('../useChannelSearch', () => ({
  useChannelSearch: () => ({
    pending: ref(search.pending.value),
    failed: ref(search.failed.value),
    retry: search.retry,
  }),
}));

function mountEmpty() {
  return mount(ChannelSearchEmpty, { global: { plugins: [i18n] } });
}

beforeEach(() => {
  search.pending.value = false;
  search.failed.value = false;
  search.retry.mockReset();
});

describe('the empty line of the channel search', () => {
  it('says no channel was found when the search answered with nobody', () => {
    expect(mountEmpty().text()).toContain('No channel found.');
  });

  it('says the search failed and offers Try again, never "No channel found"', async () => {
    search.failed.value = true;
    const empty = mountEmpty();

    expect(empty.text()).not.toContain('No channel found.');
    expect(empty.text()).toContain('The search failed.');

    await empty.get('[data-slot="channel-search-retry"]').trigger('click');

    expect(search.retry).toHaveBeenCalledTimes(1);
  });

  it('says Searching, not a failure, while the answer is on its way', () => {
    search.pending.value = true;
    search.failed.value = true;

    expect(mountEmpty().text()).toContain('Searching every channel...');
  });
});
