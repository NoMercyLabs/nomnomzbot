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

import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

// An empty list is drawn by <EmptyState>, with the title of its own screen. These numbers count the files that do
// not do so yet; they only go down. Lower the number when you clean a file. A failure prints every file that counts.
const FILES_WITH_OWN_EMPTY_BLOCK = 39;
const LISTS_WITHOUT_OWN_TITLE = 0;

const src = join(__dirname, '..');
const ownEmptyBlock = /<(?:p|div|li|span)\b[^>]*\bv-(?:else-)?if="[^"]*\.length === 0/;
const ownTitle = /empty-title=|#empty/;

type VueFile = {
  path: string;
  text: string;
};

const files = ['components', 'layouts', 'views'].flatMap((folder) =>
  readdirSync(join(src, folder), { recursive: true, encoding: 'utf8' })
    .filter((name) => name.endsWith('.vue'))
    .map((name) => {
      const path = join(src, folder, name);

      return {
        path: relative(src, path).replaceAll('\\', '/'),
        text: readFileSync(path, 'utf8'),
      } as const satisfies VueFile;
    }));

// The files that count when there are more than the limit, so a red test names them.
function overLimit(paths: string[], limit: number): string[] {
  return paths.length > limit
    ? paths
    : [];
}

describe('the empty state of a screen', () => {
  it('is drawn by the shared part in no fewer files than before', () => {
    const own = files.filter((file) => ownEmptyBlock.test(file.text)).map((file) => file.path);

    expect(overLimit(own, FILES_WITH_OWN_EMPTY_BLOCK)).toEqual([]);
  });

  it('carries the title of its own screen in no fewer lists than before', () => {
    const untitled = files
      .filter((file) => file.path.startsWith('views/') && file.text.includes('<ListPanel'))
      .filter((file) => !ownTitle.test(file.text))
      .map((file) => file.path);

    expect(overLimit(untitled, LISTS_WITHOUT_OWN_TITLE)).toEqual([]);
  });
});
