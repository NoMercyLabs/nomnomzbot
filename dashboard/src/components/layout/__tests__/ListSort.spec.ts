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
import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';

import { chooseSort, flipSort, sortKeys } from '@/__tests__/listSortMenu';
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

let view: VueWrapper | undefined;

function mountSort(options: readonly { value: string; label: string }[], rowCount = 5): VueWrapper {
  view = mount(ListSort, {
    props: {
      label: 'Sort by',
      options,
      direction: 'asc',
      rowCount,
      modelValue: 'name',
    },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  return view;
}

afterEach(() => {
  view?.unmount();
  document.body.innerHTML = '';
});

// Stoney 2026-12-06, on the Pipelines sort (a dropdown) beside the segmented sorts on the other pages: "there is a
// 100th version of this component?" A sort looks the same on every list, whatever the number of keys.
describe('ListSort', () => {
  it.each([
    { options: TWO },
    { options: FOUR },
  ])('is one button that names the open key and opens a menu with every key', async ({ options }) => {
    mountSort(options);

    const trigger = document.body.querySelector('[data-list-sort]')!;

    expect(trigger.getAttribute('aria-label')).toBe('Sort by: A to Z');
    expect(document.body.querySelector('[data-segmented]')).toBeNull();
    expect(await sortKeys()).toEqual(options.map((option) => option.label));
  });

  it('switches the key when a person picks another one', async () => {
    const wrapper = mountSort(FOUR);

    await chooseSort('Most used');

    expect(wrapper.emitted('update:modelValue')).toEqual([['uses']]);
  });

  it('flips the direction from the last item of its menu', async () => {
    const wrapper = mountSort(TWO);

    await flipSort();

    expect(wrapper.emitted('flip')).toHaveLength(1);
  });

  it.each([0, 1])('is not there for a list of %i rows', (rowCount) => {
    mountSort(TWO, rowCount);

    expect(document.body.querySelector('[data-list-sort]')).toBeNull();
  });
});
