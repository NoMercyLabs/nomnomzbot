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

// An event sample the author edited is saved with the widget as the project file `events/<type>.json`
// (server event-sample-files.js). The editor keeps these files out of its code: they are split off when the
// window opens and joined back in for Save, in the shape editor.js sends.
import type { EditorFiles } from '@/composables/useEditorBridge';
import type { JsonObject, JsonValue } from '@/lib/json';

export type EventSamples = Readonly<Record<string, JsonObject>>;

const EVENT_FOLDER = 'events/';
const EVENT_EXTENSION = '.json';
const JSON_INDENT = 2;

export function eventPathOf(type: string): string {
  return `${EVENT_FOLDER}${type}${EVENT_EXTENSION}`;
}

export function eventTypeOf(path: string): string | null {
  if (!path.startsWith(EVENT_FOLDER) || !path.endsWith(EVENT_EXTENSION))
    return null;

  const type = path.slice(EVENT_FOLDER.length, -EVENT_EXTENSION.length);

  return type === '' || type.includes('/')
    ? null
    : type;
}

export function isJsonObject(value: JsonValue | undefined): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** The text as a JSON object, or null when it is not JSON or not an object. */
export function parseSampleObject(text: string): JsonObject | null {
  try {
    const value: JsonValue = JSON.parse(text);

    return isJsonObject(value)
      ? value
      : null;
  } catch {
    return null;
  }
}

/** The project files split into the code the editor shows and the saved samples by event type. */
export function splitSampleFiles(files: EditorFiles) {
  const code: Record<string, string> = {};
  const samples: Record<string, JsonObject> = {};

  for (const [path, text] of Object.entries(files)) {
    const type = eventTypeOf(path);
    const sample = type === null
      ? null
      : parseSampleObject(text);

    // A sample file that is not a JSON object is ignored: the stock sample stays in force for that type.
    if (type === null) {
      code[path] = text;
    } else if (sample !== null) {
      samples[type] = sample;
    }
  }

  return { code, samples } as const satisfies { code: EditorFiles; samples: EventSamples };
}

/** The save payload: the code files plus one `events/<type>.json` per edited sample. */
export function joinSampleFiles(code: EditorFiles, samples: EventSamples): EditorFiles {
  const files: Record<string, string> = { ...code };

  for (const [type, sample] of Object.entries(samples)) {
    files[eventPathOf(type)] = formatSample(sample);
  }

  return files;
}

export function formatSample(sample: JsonValue): string {
  return JSON.stringify(sample, null, JSON_INDENT);
}
