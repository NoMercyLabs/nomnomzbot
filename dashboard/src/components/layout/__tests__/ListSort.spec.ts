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
import { describe, expect, it } from 'vitest';

import ListSort from '@/components/layout/ListSort.vue';
import { i18n } from '@/i18n';

const TWO = [
  { value: 'name', label: 'A to Z' },
  { value: 'updated', label: 'Last edited' },
] as const;

const FOUR = [
  ...TWO,
  { value: 'lastRun', label: 'Last run' },
  { value: 'uses', label: 'Most used' },
] as const;

function mountSort(options: readonly { value: string; label: string }[]) {
  return mount(ListSort, {
    props: {
      label: 'Sort by',
      options,
      direction: 'asc',
      modelValue: 'name',
    },
    global: { plugins: [i18n] },
  });
}

// Stoney 2026-12-06, on the Pipelines sort (a dropdown) beside the segmented sorts on the other pages: "there is a
// 100th version of this component?" A sort looks the same on every list, whatever the number of keys.
describe('ListSort', () => {
  it('shows the keys as one segmented control and one flip button for two keys and for four', () => {
    for (const options of [TWO, FOUR]) {
      const view = mountSort(options);

      expect(view.findAll('[data-segmented] button').map((button) => button.text()))
        .toEqual(options.map((option) => option.label));

      expect(view.find('[data-list-sort-select]').exists()).toBe(false);
      expect(view.findAll('[data-list-sort-flip]')).toHaveLength(1);
    }
  });

  it('switches the key when a person picks another one', async () => {
    const view = mountSort(FOUR);

    await view.findAll('[data-segmented] button')[3]?.trigger('click');

    expect(view.emitted('update:modelValue')).toEqual([['uses']]);
  });

  it('flips the direction from its arrow button', async () => {
    const view = mountSort(TWO);

    await view.find('[data-list-sort-flip]').trigger('click');

    expect(view.emitted('flip')).toHaveLength(1);
  });
});
