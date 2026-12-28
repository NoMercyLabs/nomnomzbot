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

// Reads the server word files (server/i18n/strings). Shared by scripts/gen-schema-words.mjs and
// the guard src/i18n/__tests__/retiredWords.spec.ts.
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { XMLParser } from 'fast-xml-parser';

// Not `new URL(…, import.meta.url)`: Vite reads that form as an asset address, and the guard spec
// that imports this file then gets a web address instead of a folder.
const here = dirname(fileURLToPath(import.meta.url));
const i18nRoot = join(here, '../../../server/i18n/');

export const stringFolders = { en: 'values', nl: 'values-nl' };

// The step titles and field labels the KMP editor shows: pipelines_block_<action type> becomes
// pipelineBlock.<action type>, pipelines_field_<field> becomes pipelineField.<field>, pipelines_option_<value>
// becomes pipelineOption.<value> (the name of a fixed choice).
export const editorWords = {
  pipelines_block_: 'pipelineBlock',
  pipelines_field_: 'pipelineField',
  pipelines_option_: 'pipelineOption',
};

export function readSchemaKeys() {
  return JSON.parse(readFileSync(`${i18nRoot}schema-i18n-keys.manifest.json`, 'utf8')).keys;
}

export function stringNameOf(schemaKey) {
  return schemaKey.replaceAll('.', '_');
}

export function readStrings(folder) {
  const parser = new XMLParser({
    ignoreAttributes: false,
    attributeNamePrefix: '',
    textNodeName: 'text',
    isArray: (name) => name === 'string',
    processEntities: true,
    trimValues: false,
    parseTagValue: false,
  });
  const words = new Map();

  // The words are split over strings.xml and topic files such as strings_builtin_replies_core.xml.
  const files = readdirSync(`${i18nRoot}strings/${folder}`)
    .filter((name) => /^strings(_[\w]+)?\.xml$/.test(name))
    .sort();

  for (const file of files) {
    const xml = parser.parse(readFileSync(`${i18nRoot}strings/${folder}/${file}`, 'utf8'));

    for (const entry of xml.resources.string ?? []) {
      words.set(entry.name, String(entry.text ?? ''));
    }
  }

  return words;
}
