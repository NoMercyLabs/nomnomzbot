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

import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { mount } from '@vue/test-utils';
import { defineComponent, effectScope, nextTick, type EffectScope } from 'vue';

import { i18n } from '@/i18n';

import { useListSort, useListSortControl } from '../useListSort';

type Row = { name: string; uses: number };

const STORAGE_KEY = 'nnz.demo.sort';
const KEYS = ['uses', 'name'] as const;
const ROWS: Row[] = [
  { name: 'beta', uses: 5 },
  { name: 'alpha', uses: 9 },
  { name: 'gamma', uses: 1 },
];

const scopes: EffectScope[] = [];

function open() {
  const scope = effectScope();

  scopes.push(scope);

  return scope.run(() => useListSort('demo', KEYS, { key: 'uses', direction: 'desc' }))!;
}

const read = (row: Row, key: (typeof KEYS)[number]): number | string =>
  key === 'uses'
    ? row.uses
    : row.name;

const names = (rows: Row[]): string[] =>
  rows.map((row): string => row.name);

const stored = (): unknown =>
  JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null');

describe('useListSort', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    scopes.splice(0).forEach((scope) => scope.stop());
  });

  it('opens in the fallback order with nothing stored', () => {
    const sort = open();

    expect(sort.key.value).toBe('uses');
    expect(sort.direction.value).toBe('desc');
    expect(names(sort.sorted(ROWS, read))).toEqual(['alpha', 'beta', 'gamma']);
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it('restores a stored order', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ key: 'name', direction: 'desc' }));

    const sort = open();

    expect(sort.key.value).toBe('name');
    expect(sort.direction.value).toBe('desc');
    expect(names(sort.sorted(ROWS, read))).toEqual(['gamma', 'beta', 'alpha']);
  });

  it('falls back when the stored key is unknown', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ key: 'color', direction: 'asc' }));

    const sort = open();

    expect(sort.key.value).toBe('uses');
    expect(sort.direction.value).toBe('desc');
  });

  it('reads a bare key stored before the direction existed', () => {
    localStorage.setItem(STORAGE_KEY, 'name');

    const sort = open();

    expect(sort.key.value).toBe('name');
    expect(sort.direction.value).toBe('asc');
    expect(names(sort.sorted(ROWS, read))).toEqual(['alpha', 'beta', 'gamma']);
  });

  it('reverses the rows when the direction flips, and stores the flip', async () => {
    const sort = open();

    sort.flip();
    await nextTick();

    expect(sort.direction.value).toBe('asc');
    expect(names(sort.sorted(ROWS, read))).toEqual(['gamma', 'beta', 'alpha']);
    expect(stored()).toEqual({ key: 'uses', direction: 'asc' });

    sort.flip();
    await nextTick();

    expect(names(sort.sorted(ROWS, read))).toEqual(['alpha', 'beta', 'gamma']);
    expect(stored()).toEqual({ key: 'uses', direction: 'desc' });
  });

  it('opens a chosen key in its first direction and stores it', async () => {
    const sort = open();

    sort.key.value = 'name';
    await nextTick();

    expect(sort.direction.value).toBe('asc');
    expect(names(sort.sorted(ROWS, read))).toEqual(['alpha', 'beta', 'gamma']);
    expect(stored()).toEqual({ key: 'name', direction: 'asc' });
  });

  it('keeps equal values in their order, in both directions', () => {
    const tied: Row[] = [
      { name: 'one', uses: 3 },
      { name: 'two', uses: 3 },
      { name: 'three', uses: 3 },
    ];
    const sort = open();

    expect(names(sort.sorted(tied, read))).toEqual(['one', 'two', 'three']);

    sort.flip();

    expect(names(sort.sorted(tied, read))).toEqual(['one', 'two', 'three']);
  });

  it('compares text with locale rules and leaves the input list alone', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ key: 'name', direction: 'asc' }));

    const sort = open();
    const mixed: Row[] = [
      { name: 'zed', uses: 1 },
      { name: 'Émile', uses: 1 },
      { name: 'adam', uses: 1 },
    ];

    expect(names(sort.sorted(mixed, read))).toEqual(['adam', 'Émile', 'zed']);
    expect(names(mixed)).toEqual(['zed', 'Émile', 'adam']);
  });
});

// Stoney 2026-12-06: "i asked for 1 uniform ui". The same keys sat in a different order on each page ("Most used,
// A to Z" on Commands, "A to Z, Most used, Last run" on Voice triggers). The default leads; the rest follow one order.
describe('useListSortControl', () => {
  afterEach(() => {
    localStorage.clear();
  });

  it('puts the default key first and the other keys in the one shared order', () => {
    let order: string[] = [];
    let chosen = '';

    mount(defineComponent({
      setup() {
        const sort = useListSortControl('order-demo', () => [
          {
            value: 'uses',
            label: 'Most used',
            newestFirst: true,
          },
          {
            value: 'lastRun',
            label: 'Last run',
            newestFirst: true,
          },
          {
            value: 'created',
            label: 'Newest',
            newestFirst: true,
          },
          { value: 'name', label: 'A to Z' },
          {
            value: 'updated',
            label: 'Last edited',
            newestFirst: true,
          },
        ]);

        order = sort.control.value.options.map((option) => option.value);
        chosen = sort.control.value.modelValue;

        return () => null;
      },
    }), { global: { plugins: [i18n] } });

    expect(order).toEqual(['uses', 'name', 'updated', 'lastRun', 'created']);
    expect(chosen).toBe('uses');
  });
});
