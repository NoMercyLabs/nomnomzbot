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

import type { WidgetSettingsField } from '@/api/widgets';
import type { TextOf } from '@/composables/useLocalizedText';
import type { JsonObject, JsonValue } from '@/lib/json';
import { DASH, humanize } from '@/lib/text';

type Row = {
  // The setting's path in the saved settings, as "colors.accent".
  key: string;
  label: string;
};

/** One saved setting as the inspector reads it out: a switch, a color, a set of chips or plain words. */
export type SettingReadout =
  (Row & { look: 'switch'; on: boolean }) |
  (Row & { look: 'color'; color: string }) |
  (Row & { look: 'chips'; items: string[] }) |
  (Row & { look: 'text'; text: string });

const HEX_COLOR = /^#(?:[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/i;

function isObject(value: JsonValue | undefined): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function plainValue(value: JsonValue | undefined): string {
  if (value === null || value === undefined)
    return DASH;

  return Array.isArray(value)
    ? value.map((entry) => plainValue(entry)).join(', ')
    : String(value);
}

// A select setting reads as its option's words; any other value as itself.
type Field = WidgetSettingsField | undefined;

function valueText(value: JsonValue | undefined, field: Field, text: TextOf): string {
  const option = field?.options?.find((candidate) => candidate.value === value);

  return option
    ? text(option.label, String(value))
    : plainValue(value);
}

function readout(row: Row, value: JsonValue | undefined, field: Field, text: TextOf) {
  if (typeof value === 'boolean')
    return {
      ...row,
      look: 'switch',
      on: value,
    } as const satisfies SettingReadout;

  if (typeof value === 'string' && (field?.type === 'color' || HEX_COLOR.test(value)))
    return {
      ...row,
      look: 'color',
      color: value,
    } as const satisfies SettingReadout;

  if (Array.isArray(value))
    return {
      ...row,
      look: 'chips',
      items: value.map((entry) => plainValue(entry)),
    } as const satisfies SettingReadout;

  return {
    ...row,
    look: 'text',
    text: valueText(value, field, text),
  } as const satisfies SettingReadout;
}

/**
 * Saved settings as labeled readouts, never raw keys or JSON: a key the widget's schema declares reads as its label,
 * any other key in words ("showIndicator" reads "Show indicator"); an object opens into one row per field
 * ("Colors › Accent") and a list of objects numbers each entry.
 */
export function settingReadouts(
  settings: JsonObject,
  fields: readonly WidgetSettingsField[],
  text: TextOf,
  path: Row | null = null,
): SettingReadout[] {
  return Object.entries(settings).flatMap(([key, value]) => {
    const field = path === null
      ? fields.find((candidate) => candidate.key === key)
      : undefined;
    const words = text(field?.label, humanize(key));
    const row = path === null
      ? { key, label: words }
      : { key: `${path.key}.${key}`, label: `${path.label} › ${words}` };

    if (isObject(value))
      return settingReadouts(value, fields, text, row);

    if (Array.isArray(value) && value.some(isObject))
      return settingReadouts(numbered(value), fields, text, row);

    return [readout(row, value, field, text)];
  });
}

// A list as an object keyed by each entry's place, counted from 1.
function numbered(list: readonly JsonValue[]): JsonObject {
  const entries = list.map((entry, index) => [String(index + 1), entry] as const);

  return Object.fromEntries(entries);
}
