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

import { useLocalStorage } from '@vueuse/core';
import { computed, type ComputedRef, type WritableComputedRef } from 'vue';

import { oneOf } from '@/lib/array';

import type { SortDirection } from './useTableSort';

export type ListSortState<Key extends string> = { key: Key; direction: SortDirection };

export type ListSort<Key extends string> = {
  key: WritableComputedRef<Key>;
  direction: ComputedRef<SortDirection>;
  // Flips the open key between ascending and descending.
  flip: () => void;
  // A new list in the open order. Numbers and text both sort; equal values keep their order.
  sorted: <Row>(rows: readonly Row[], read: (row: Row, key: Key) => number | string) => Row[];
};

function directionOf(value: string | undefined): SortDirection | undefined {
  return oneOf(['asc', 'desc'], value);
}

// The sort of a list that has no table head (a card list, a panel of rows). It lives in localStorage under
// `nnz.<listId>.sort`, so a person's choice stays across visits. A stored key that is not in `keys` falls back,
// and a bare key from before the direction was stored (the old Commands value) still reads. A key a person
// chooses opens in the fallback's direction when it is the fallback key, and ascending (A to Z) otherwise.
export function useListSort<const Key extends string>(
  listId: string,
  keys: readonly [Key, ...Key[]],
  fallback: ListSortState<Key>,
) {
  function firstDirection(key: Key): SortDirection {
    return key === fallback.key
      ? fallback.direction
      : 'asc';
  }

  function parse(raw: string): ListSortState<Key> {
    const bare = oneOf(keys, raw);

    if (bare !== undefined)
      return { key: bare, direction: firstDirection(bare) };

    try {
      const parsed: { key?: string; direction?: string } = JSON.parse(raw);
      const key = oneOf(keys, parsed.key);
      const direction = directionOf(parsed.direction);

      return key !== undefined && direction !== undefined
        ? { key, direction }
        : fallback;
    } catch {
      return fallback;
    }
  }

  const state = useLocalStorage<ListSortState<Key>>(`nnz.${listId}.sort`, fallback, {
    writeDefaults: false,
    serializer: {
      read: parse,
      write: (value: ListSortState<Key>): string => JSON.stringify(value),
    },
  });

  const key = computed<Key>({
    get: () => state.value.key,
    set: (next) => {
      state.value = { key: next, direction: firstDirection(next) };
    },
  });

  const direction = computed<SortDirection>(() => state.value.direction);

  function flip(): void {
    state.value = {
      key: state.value.key,
      direction: direction.value === 'asc'
        ? 'desc'
        : 'asc',
    };
  }

  function sorted<Row>(
    rows: readonly Row[],
    read: (row: Row, key: Key) => number | string,
  ): Row[] {
    const sign = direction.value === 'asc'
      ? 1
      : -1;
    const open = key.value;

    return [...rows].sort((a, b) => {
      const left = read(a, open);
      const right = read(b, open);

      if (typeof left === 'number' && typeof right === 'number')
        return sign * (left - right);

      return sign * String(left).localeCompare(String(right));
    });
  }

  return {
    key,
    direction,
    flip,
    sorted,
  } as const satisfies ListSort<Key>;
}
