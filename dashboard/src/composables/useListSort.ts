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
import { useI18n } from 'vue-i18n';

import { oneOf } from '@/lib/array';
import { compareText } from '@/lib/order';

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
// chooses opens in the fallback's direction when it is the fallback key, descending when it is in
// `opensDescending` (a date or a count: the newest or the most first), and ascending (A to Z) otherwise.
export function useListSort<const Key extends string>(
  listId: string,
  keys: readonly [Key, ...Key[]],
  fallback: ListSortState<Key>,
  opensDescending: readonly Key[] = [],
) {
  function firstDirection(key: Key): SortDirection {
    if (key === fallback.key)
      return fallback.direction;

    return opensDescending.includes(key)
      ? 'desc'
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

      return sign * compareText(String(left), String(right));
    });
  }

  return {
    key,
    direction,
    flip,
    sorted,
  } as const satisfies ListSort<Key>;
}

// `newestFirst` marks a date or a count: choosing it shows the newest or the most first.
export type ListSortOption<Key extends string> = {
  value: Key;
  label: string;
  newestFirst?: true;
};

// The props of a ListSort control, bound in one go (`<ListSort v-bind="sort.control.value" />`), so every list
// wires its sort the same way.
export type ListSortControl<Key extends string> = {
  modelValue: Key;
  'onUpdate:modelValue': (next: Key) => void;
  direction: SortDirection;
  onFlip: () => void;
  label: string;
  options: readonly ListSortOption<Key>[];
};

// A sort with its control, handed from a page to the list part it renders.
export type ListSortWithControl<Key extends string> = ListSort<Key> & {
  control: ComputedRef<ListSortControl<Key>>;
};

// After the default, every list shows its keys in this order; a key not named here follows them.
const SHARED_ORDER = ['name', 'updated', 'lastRun', 'created', 'uses', 'lastSeen'] as const satisfies readonly string[];

function rank(key: string): number {
  const at = SHARED_ORDER.findIndex((shared) => shared === key);

  return at === -1
    ? SHARED_ORDER.length
    : at;
}

type SortOptions<Key extends string> = readonly [ListSortOption<Key>, ...ListSortOption<Key>[]];

function inSharedOrder<Key extends string>([first, ...rest]: SortOptions<Key>) {
  const others = [...rest].sort((a, b) => rank(a.value) - rank(b.value));

  return [first, ...others] as const satisfies SortOptions<Key>;
}

// A list's sort and the control that changes it. The first option is the one a new visitor sees; the rest
// follow the shared order, so the same key sits in the same place on every page.
export function useListSortControl<const Key extends string>(
  listId: string,
  given: () => readonly [ListSortOption<Key>, ...ListSortOption<Key>[]],
  label?: () => string,
) {
  const { t } = useI18n();
  const options = () => inSharedOrder(given());
  const initial = options();
  const first = initial[0];
  const rest = initial.slice(1).map((option) => option.value);
  const keys: [Key, ...Key[]] = [first.value, ...rest];
  const descending = initial.filter((option) => option.newestFirst).map((option) => option.value);
  const sort = useListSort(
    listId,
    keys,
    {
      key: first.value,
      direction: first.newestFirst
        ? 'desc'
        : 'asc',
    },
    descending,
  );

  const control = computed(() => ({
    modelValue: sort.key.value,
    'onUpdate:modelValue': (next: Key) => {
      sort.key.value = next;
    },
    direction: sort.direction.value,
    onFlip: sort.flip,
    label: label?.() ?? t('listSort.label'),
    options: options(),
  }) as const satisfies ListSortControl<Key>);

  return { ...sort, control };
}

// The sort keys most lists share: a name and the dates the bot keeps on a record.
export type RecordSortKey = 'updated' | 'name' | 'lastRun' | 'created';

type SortableRecord = {
  name: string;
  updatedAt?: string | null;
  createdAt?: string | null;
  lastRanAt?: string | null;
};

const RECORD_DATES = {
  updated: 'updatedAt',
  created: 'createdAt',
  lastRun: 'lastRanAt',
} as const satisfies Record<Exclude<RecordSortKey, 'name'>, keyof SortableRecord>;

// A record without the date (a script that never ran) counts as the oldest.
export function recordSortValue(row: SortableRecord, key: RecordSortKey): number | string {
  if (key === 'name')
    return row.name;

  const at = row[RECORD_DATES[key]];

  return at
    ? Date.parse(at)
    : 0;
}

// A list sorted by the shared record keys, in the order given; the first is what a new visitor sees.
export function useRecordSort(listId: string, keys: readonly [RecordSortKey, ...RecordSortKey[]]) {
  const { t } = useI18n();
  const option = (key: RecordSortKey) =>
    key === 'name'
      ? { value: key, label: t('listSort.keys.name') } as const satisfies ListSortOption<RecordSortKey>
      : {
        value: key,
        label: t(`listSort.keys.${key}`),
        newestFirst: true,
      } as const satisfies ListSortOption<RecordSortKey>;

  const [first, ...rest] = keys;

  return useListSortControl<RecordSortKey>(listId, () => [option(first), ...rest.map(option)]);
}
