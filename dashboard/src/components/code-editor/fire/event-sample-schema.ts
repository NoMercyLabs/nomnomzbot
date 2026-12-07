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

// A JSON schema built from a sample's own keys and value types (server event-data-tabs.js schemaOf), so an
// event tab underlines a wrong type or an unknown key.
import type { JsonValue } from '@/lib/json';

type SchemaType = 'string' | 'number' | 'boolean' | 'array' | 'object';

export type SampleSchema = {
  type?: SchemaType;
  items?: SampleSchema;
  properties?: Record<string, SampleSchema>;
  additionalProperties?: boolean;
};

function primitiveType(value: string | number | boolean): SchemaType {
  switch (typeof value) {
    case 'string':
      return 'string';
    case 'number':
      return 'number';
    default:
      return 'boolean';
  }
}

type JsonFields = Readonly<Record<string, JsonValue | undefined>>;

function propertiesOf(value: JsonFields): Record<string, SampleSchema> {
  const properties: Record<string, SampleSchema> = {};

  for (const [key, inner] of Object.entries(value)) {
    properties[key] = inner === undefined
      ? {}
      : schemaOf(inner);
  }

  return properties;
}

function schemaOf(value: JsonValue): SampleSchema {
  if (value === null)
    return {};

  if (Array.isArray(value)) {
    const first = value[0];

    return first === undefined
      ? { type: 'array' }
      : { type: 'array', items: schemaOf(first) };
  }

  if (typeof value !== 'object')
    return { type: primitiveType(value) };

  return { type: 'object', properties: propertiesOf(value) };
}

/**
 * Only the top level is closed: the event's own fields are known, what sits inside an object field is not.
 * An event the bot has no example of (the streamer's own script sends it) may hold anything.
 */
export function sampleSchemaOf(sample: JsonValue, known: boolean) {
  if (!known)
    return { type: 'object' } as const satisfies SampleSchema;

  const schema = schemaOf(sample);

  return schema.type === 'object'
    ? { ...schema, additionalProperties: false } as const satisfies SampleSchema
    : schema;
}
