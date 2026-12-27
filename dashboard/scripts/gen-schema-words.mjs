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

// The bot's schema labels (pipeline actions, widget settings, template helpers) are LocalizedText keys that
// the server lists in server/i18n/schema-i18n-keys.manifest.json. Their words live once, in the KMP app's
// strings.xml (key dots become underscores). This copies every key that has words into
// src/i18n/schema/<locale>.json, so the dashboard shows the same words without a second copy to edit. It also
// copies the KMP step titles, which the server does not name.
// Run: npm run gen:schema-words. A key without words in strings.xml is left out; the page falls back.
// With --check it writes nothing and exits 1 when a committed file differs from what it would write.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import {
  editorWords,
  readSchemaKeys,
  readStrings,
  stringFolders,
  stringNameOf,
} from './lib/serverStrings.mjs';

const root = fileURLToPath(new URL('../../', import.meta.url));
const checkOnly = process.argv.includes('--check');

const keys = readSchemaKeys();

// Compose escapes quotes and new lines with a backslash.
function unescapeCompose(text) {
  return text.replace(/\\(.)/g, (_match, char) =>
    char === 'n'
      ? '\n'
      : char);
}

// vue-i18n reads { } @ $ | as message syntax; a literal one is written as {'x'}.
function escapeVueI18n(text) {
  return text.replace(/[{}@$|]/g, (char) => `{'${char}'}`);
}

function place(tree, key, value) {
  const parts = key.split('.');
  let node = tree;

  for (const part of parts.slice(0, -1)) {
    if (typeof node[part] === 'string')
      throw new Error(`${key}: "${part}" is both a word and a group`);

    node[part] ??= {};
    node = node[part];
  }

  node[parts.at(-1)] = value;
}

// A word with a Compose format argument (%1$s) is a sentence for another place, so it stays out.
function editorTitles(words) {
  return Object.entries(editorWords).flatMap(([prefix, group]) =>
    [...words.entries()]
      .filter(([name, text]) =>
        name.startsWith(prefix) && !text.includes('%'))
      .map(([name, text]) =>
        [`${group}.${name.slice(prefix.length)}`, text]));
}

for (const [locale, folder] of Object.entries(stringFolders)) {
  const words = readStrings(folder);
  const tree = {};
  let count = 0;

  for (const key of [...keys].sort()) {
    const text = words.get(stringNameOf(key));

    if (text === undefined) continue;

    // vue-i18n nests on dots, so a key that is also another key's group (queue.mine and queue.mine.count)
    // cannot hold words; it is left out and the page falls back.
    try {
      place(tree, key, escapeVueI18n(unescapeCompose(text)));
      count += 1;
    } catch (error) {
      console.warn(`${locale}: skipped ${error.message}`);
    }
  }

  for (const [key, text] of editorTitles(words).sort()) {
    place(tree, key, escapeVueI18n(unescapeCompose(text)));
  }

  const target = `${root}dashboard/src/i18n/schema/${locale}.json`;
  const content = `${JSON.stringify(tree, null, 2)}\n`;

  if (!checkOnly) {
    writeFileSync(target, content);
  } else if (readFileSync(target, 'utf8') !== content) {
    console.error(`${locale}: src/i18n/schema/${locale}.json is stale; run npm run gen:schema-words`);
    process.exitCode = 1;
  }

  console.log(`${locale}: ${count} of ${keys.length} keys`);
}
