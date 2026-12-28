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

import type { Choice } from './OptionSelect.vue';

// The choices of a select, plus the stored value when the list does not hold it: an old value stays visible
// and is saved again as it was, until a person picks another one.
export function withStoredChoice(
  listed: readonly Choice[],
  stored: string,
  label: string = stored,
) {
  return stored === '' || listed.some((choice) => choice.value === stored)
    ? listed
    : [...listed, { value: stored, label }] as const satisfies readonly Choice[];
}
