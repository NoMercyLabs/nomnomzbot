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

import { useTimeoutFn } from '@vueuse/core';
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

type RowKey = string | number;

const GROUP_MS = 5000;
const READ_IN_FULL = 3;

// What a screen reader hears of the rows that arrive in a live list. Rows are gathered for a moment: a few are
// read in full, more are only counted, so a busy chat never talks without end. `wordsOf` is asked at the end of
// the moment, so a row that was removed by then is not read.
export function useArrivalAnnouncement(
  wordsOf: (arrived: ReadonlySet<RowKey>) => readonly (string | null)[],
) {
  const { t } = useI18n();
  const announcement = ref('');
  const waiting = new Set<RowKey>();

  function describe(rows: readonly (string | null)[]): string {
    const words = rows.filter((row) => row !== null);

    if (rows.length === 0)
      return '';

    return rows.length <= READ_IN_FULL && words.length === rows.length
      ? words.join('\n')
      : t('common.list.arrived', { count: rows.length });
  }

  const group = useTimeoutFn(
    () => {
      announcement.value = describe(wordsOf(waiting));
      waiting.clear();
    },
    GROUP_MS,
    { immediate: false },
  );

  function announce(arrived: readonly RowKey[]): void {
    if (arrived.length === 0) return;

    arrived.forEach((key) => waiting.add(key));

    if (group.isPending.value) return;

    // The same words twice in a row are only read again when the line was empty in between.
    announcement.value = '';
    group.start();
  }

  return { announcement, announce };
}
