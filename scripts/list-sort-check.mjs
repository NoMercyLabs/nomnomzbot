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

// Counts the list views of the dashboard that have no sort (S-LIST-SORT: "Every list should be sortable").
//
//   node scripts/list-sort-check.mjs
//
// A list view is a .vue file under dashboard/src/views that renders a ListPanel or loops over rows with v-for.
// It is sorted when it uses ListSort (the shared control), useListSort or useTableSort. The script only
// reports: it prints the count and each file, and always exits 0. It does not fail the build yet.

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const views = join(root, 'dashboard', 'src', 'views');

const LIST = /<ListPanel\b|\bv-for="\(?\s*(row|item|entry|\w*Row|\w*Item)\b[^"]*\bin\b/;
const SORTED = /\bListSort\b|\buseListSort\b|\buseTableSort\b/;
// A file that is not a list a person sorts (fixed navigation, legal text) says so in one line: `list-sort-exempt: <reason>`.
const EXEMPT = /list-sort-exempt:\s*\S/;

function vueFiles(folder) {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__'
        ? []
        : vueFiles(path);

    return entry.name.endsWith('.vue')
      ? [path]
      : [];
  });
}

const lists = vueFiles(views).filter((file) => LIST.test(readFileSync(file, 'utf8')));
const unsorted = lists.filter((file) => {
  const source = readFileSync(file, 'utf8');

  return !SORTED.test(source) && !EXEMPT.test(source);
});

console.log(`List views without a sort: ${unsorted.length} of ${lists.length}`);

for (const file of unsorted)
  console.log(relative(root, file));
