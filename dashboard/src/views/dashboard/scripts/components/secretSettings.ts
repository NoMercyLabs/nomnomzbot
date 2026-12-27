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

import type { JsonObject, JsonValue } from '@/lib/json';

// A settings form has no secret field type, so a key says it is one. A webhook address carries its
// own token; the other words are the ones the bot refuses in a command's config.
const SECRET_KEY = /secret|token|password|apikey|webhook|credential|authorization|bearer/;

export type CopiedSettings = {
  values: JsonObject;
  omitted: string[];
};

function isSecret(key: string): boolean {
  return SECRET_KEY.test(key.toLowerCase().replaceAll(/[^a-z]/g, ''));
}

// The values of a script's settings for a copy of it: a copy never carries a secret of the first one.
export function withoutSecrets(values: JsonObject): CopiedSettings {
  const omitted = new Set<string>();

  function clean(value: JsonValue): JsonValue {
    if (Array.isArray(value))
      return value.map(clean);

    return value !== null && typeof value === 'object'
      ? cleanObject(value)
      : value;
  }

  function cleanObject(object: JsonObject): JsonObject {
    const kept: JsonObject = {};

    for (const [key, value] of Object.entries(object)) {
      if (value === undefined) continue;

      if (!isSecret(key)) {
        kept[key] = clean(value);
      } else if (value !== '') {
        omitted.add(key);
      }
    }

    return kept;
  }

  return { values: cleanObject(values), omitted: [...omitted] };
}
