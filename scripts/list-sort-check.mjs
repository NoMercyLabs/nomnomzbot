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
// It has a sort control when it uses ListSort (the shared control), useListSort or useTableSort. It is ordered
// when it has such a control, or uses the order.ts helpers (byText, sortedByText, compareText, newestFirst,
// highestFirst), toSorted or .sort, or carries a marker comment "list-order: <reason>" for a list whose order the
// user or the data source sets (steps, layers, queues, priority rules, a fixed sequence). The script prints
// both counts and each file that is not ordered. It exits 1 on a list that is not ordered, and on more lists
// without a sort control than the ceiling. Lower the ceiling when the count drops; never raise it.
//
// Exemption: a file that loops over a fixed set that is not a list (the rows of a form, where the order is
// the person's own or the screen's layout) carries a comment `list-sort-exempt: <reason>`. It is then
// counted as neither a list nor an unsorted one.

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const views = join(root, 'dashboard', 'src', 'views');
const UNSORTED_CEILING = 70;

const LIST = /<ListPanel\b|\bv-for="\(?\s*(row|item|entry|\w*Row|\w*Item)\b[^"]*\bin\b/;
const SORTED = /\bListSort\b|\buseListSort\b|\buseTableSort\b/;
const ORDERED = /\b(?:byText|sortedByText|compareText|newestFirst|highestFirst|toSorted)\b|\.sort\(|list-order:\s*\S/;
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

const lists = vueFiles(views).filter((file) => {
  const text = readFileSync(file, 'utf8');

  return LIST.test(text) && !EXEMPT.test(text);
});
const unsorted = lists.filter((file) => !SORTED.test(readFileSync(file, 'utf8')));
const unordered = unsorted.filter((file) => !ORDERED.test(readFileSync(file, 'utf8')));

console.log(`List views without a sort control: ${unsorted.length} of ${lists.length}`);
console.log(`List views not ordered (no control, no order helper, no list-order marker): ${unordered.length} of ${lists.length}`);

for (const file of unordered)
  console.log(relative(root, file));

if (unsorted.length > UNSORTED_CEILING)
  console.log(`More lists without a sort control than the ceiling of ${UNSORTED_CEILING}.`);

if (unordered.length > 0 || unsorted.length > UNSORTED_CEILING)
  process.exitCode = 1;
