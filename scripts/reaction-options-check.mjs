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

// Counts the reaction selectors of the dashboard that lack an option (S-REACTION-ALL: "there are still reaction
// type selectors that don't have all options").
//
//   node scripts/reaction-options-check.mjs
//
// A reaction selector is one use of the shared ReplyModeField, plus the New command dialog, which keeps its own list.
// Every selector must offer Text, Random reply, Code and Actions:
//   - a ReplyModeField that passes no simple-options gets all four from the field itself;
//   - one that passes simple-options (the command editor) must list text, random and code itself;
//   - the New command dialog must list template, random and code, and Actions (value "actions").
// The script prints the count of selectors with every option and exits 1 when one is missing.

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const src = join(root, 'dashboard', 'src');

const FIELD_TAG = /<ReplyModeField\b[^>]*>/g;
const NEW_COMMAND = join(src, 'views', 'dashboard', 'commands', 'components', 'NewCommandDialog.vue');

function vueFiles(folder) {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__' || entry.name === 'node_modules'
        ? []
        : vueFiles(path);

    return entry.name.endsWith('.vue')
      ? [path]
      : [];
  });
}

const hasAll = (text, values) => values.every((value) => text.includes(value));

const selectors = [];

for (const file of vueFiles(src)) {
  const text = readFileSync(file, 'utf8');

  for (const tag of text.matchAll(FIELD_TAG)) {
    const own = /simple-options|simpleOptions/.test(tag[0]);

    selectors.push({
      file,
      complete: !own || hasAll(text, ["value: 'text'", "value: 'random'", "value: 'code'"]),
    });
  }
}

const dialog = readFileSync(NEW_COMMAND, 'utf8');

selectors.push({
  file: NEW_COMMAND,
  complete: hasAll(dialog, ['value="template"', 'value="random"', 'value="code"', 'value="actions"']),
});

const complete = selectors.filter((selector) => selector.complete);

console.log(`Reaction selectors with every option: ${complete.length} of ${selectors.length}`);

for (const selector of selectors.filter((item) => !item.complete))
  console.log(`missing options: ${relative(root, selector.file)}`);

process.exit(complete.length < selectors.length ? 1 : 0);
