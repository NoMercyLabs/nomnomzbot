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

import type { KeyValueItem } from '@/components/layout/keyValueItem';
import type { JsonObject, JsonValue } from '@/lib/json';

function isObject(value: JsonValue | undefined): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function plainValue(value: JsonValue | undefined): string {
  if (value === null || value === undefined)
    return '-';

  return Array.isArray(value)
    ? value.map((entry) => plainValue(entry)).join(', ')
    : String(value);
}

/**
 * Saved settings as labeled rows, never raw JSON: an object opens into one row per field, labeled with its path
 * ("colors › accent"); a list of objects numbers each entry ("rules › 1 › word").
 */
export function settingRows(settings: JsonObject, prefix: string = ''): KeyValueItem[] {
  return Object.entries(settings).flatMap(([key, value]) => {
    const label = prefix === ''
      ? key
      : `${prefix} › ${key}`;

    if (isObject(value))
      return settingRows(value, label);

    if (Array.isArray(value) && value.some(isObject))
      return settingRows(numbered(value), label);

    return [{ label, value: plainValue(value) }];
  });
}

// A list as an object keyed by each entry's place, counted from 1.
function numbered(list: readonly JsonValue[]): JsonObject {
  const entries = list.map((entry, index) => [String(index + 1), entry] as const);

  return Object.fromEntries(entries);
}
