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

// The stock sample of an event as the fire bar sends it (server preview.js sampleFor). A widget that filters on
// one of its own settings (rewardId, ...) would ignore a made-up id, so an id field of the sample takes the
// value of the setting that names the same id.
import type { JsonObject, JsonValue } from '@/lib/json';
import { isJsonObject } from './event-sample-files';

// rewardId, reward_id and RewardId name the same thing.
const ID_KEY_NOISE = /[_\-\s]/g;

function idKeyOf(key: string): string {
  return key.replace(ID_KEY_NOISE, '').toLowerCase();
}

function settingIds(settings: JsonObject): Map<string, string | number> {
  const ids = new Map<string, string | number>();

  for (const [key, value] of Object.entries(settings)) {
    const isId = idKeyOf(key).endsWith('id');

    if (isId && (typeof value === 'number' || (typeof value === 'string' && value !== ''))) {
      ids.set(idKeyOf(key), value);
    }
  }

  return ids;
}

export function stockSampleOf(samples: JsonObject, type: string): JsonValue {
  return samples[type] ?? samples._default ?? {};
}

export function withSettingIds(sample: JsonValue, settings: JsonObject): JsonValue {
  const ids = settingIds(settings);

  if (ids.size === 0 || !isJsonObject(sample))
    return sample;

  const merged: JsonObject = { ...sample };

  for (const field of Object.keys(sample)) {
    const id = ids.get(idKeyOf(field));

    if (id !== undefined) {
      merged[field] = id;
    }
  }

  return merged;
}

/** The stock sample of an event with the widget's setting ids filled in. */
export function defaultSampleOf(stock: JsonObject, type: string, settings: JsonObject): JsonValue {
  return withSettingIds(stockSampleOf(stock, type), settings);
}

/** What a fire sends a widget: its own saved sample for the event, else the default sample. */
export function widgetSampleOf(
  type: string,
  stock: JsonObject,
  saved: Readonly<Record<string, JsonObject>>,
  settings: JsonObject,
): JsonValue {
  return saved[type] ?? defaultSampleOf(stock, type, settings);
}
