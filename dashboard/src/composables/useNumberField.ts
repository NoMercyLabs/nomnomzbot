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

import { ref, watch, type Ref } from 'vue';

export type NumberFieldOptions = {
  // The value the server holds; the box follows it whenever it changes.
  stored: () => number | undefined;
  fewest: number;
  // The most the server accepts, once it is known.
  most: () => number | undefined;
  // Called only with a whole number inside the range that differs from the stored value.
  commit: (next: number) => void;
};

export type NumberField = {
  text: Ref<string>;
  save: () => void;
};

// A number box that saves when it loses focus or Enter is pressed: the text is made a whole number, held inside
// the range, shown back in the box, and sent only when it differs from what the server holds.
export function useNumberField(options: NumberFieldOptions) {
  const text = ref('');

  function shown(value: number | undefined): string {
    return Number.isFinite(value)
      ? String(value)
      : '';
  }

  text.value = shown(options.stored());

  // A change made elsewhere never overwrites a number somebody is typing.
  watch(options.stored, (current, before) => {
    if (String(text.value) === shown(before)) {
      text.value = shown(current);
    }
  });

  function save(): void {
    const typed = String(text.value).trim();
    const parsed = Math.trunc(Number(typed));

    // An emptied box, or text that is no number, goes back to the last value. Number('') is 0, never what was meant.
    if (typed === '' || !Number.isFinite(parsed)) {
      text.value = shown(options.stored());

      return;
    }

    const next = Math.min(options.most() ?? parsed, Math.max(options.fewest, parsed));

    text.value = String(next);

    if (next !== options.stored()) {
      options.commit(next);
    }
  }

  return { text, save } as const satisfies NumberField;
}
