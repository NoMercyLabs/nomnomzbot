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
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';

import type { LimitRow } from '../limitRows';
import LimitSection from '../components/LimitSection.vue';

const row = (key: string, label: string, used: number, limit: number): LimitRow => ({
  key,
  label,
  unit: 'count',
  used,
  limit,
  percent: Math.round((used / limit) * 100),
  level: 'ok',
  baseline: 0,
});

// Alphabetical order and fullness order differ, so each key must visibly reorder the rows.
const rows = [
  row('b', 'Banana', 90, 100),
  row('a', 'Apple', 10, 100),
  row('c', 'Cherry', 50, 100),
];

let mounted: VueWrapper | undefined;

async function shown(): Promise<string[]> {
  mounted = mount(LimitSection, {
    props: {
      group: 'test-sort',
      title: 'Counts',
      description: 'Counts used',
      rows,
    },
    global: { plugins: [i18n] },
  });

  await flushPromises();

  return order();
}

function order(): string[] {
  return (mounted as VueWrapper)
    .findAll('[data-limit-row]')
    .map((meter) => ['Apple', 'Banana', 'Cherry'].find((name) => meter.text().includes(name)) ?? '');
}

async function choose(label: string): Promise<void> {
  const segment = (mounted as VueWrapper)
    .findAll('[data-list-sort] [data-segmented] button')
    .find((button) => button.text() === label);

  await segment!.trigger('click');
  await flushPromises();
}

beforeEach(() => {
  window.localStorage.clear();
});

afterEach(() => {
  mounted?.unmount();
  mounted = undefined;
});

describe('LimitSection sort', () => {
  it('opens A to Z and reorders the real rows by how full they are', async () => {
    expect(await shown()).toEqual(['Apple', 'Banana', 'Cherry']);

    await choose('Most used');

    expect(order()).toEqual(['Banana', 'Cherry', 'Apple']);
  });
});
