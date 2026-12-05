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

import { describe, expect, it } from 'vitest';

import { fileTreeRows, foldersOf } from '../file-tree';

const PATHS = [
  'index.vue',
  'components/BSODScreen.vue',
  'components/screens/BlueScreen10.vue',
  'components/screens/BiosScreen.vue',
  'assets.ts',
] as const;

// Stoney, 2026-12-05: "Make sure you use a file tree and not full relative paths for each file".
describe('fileTreeRows', () => {
  it('nests every file under its folders, folders first, each level by name, with the depth of each row', () => {
    const rows = fileTreeRows(PATHS, new Set<string>());

    expect(rows.map((row) => `${'  '.repeat(row.depth)}${row.kind === 'folder'
      ? '/'
      : ''}${row.name}`)).toEqual([
      '/components',
      '  /screens',
      '    BiosScreen.vue',
      '    BlueScreen10.vue',
      '  BSODScreen.vue',
      'assets.ts',
      'index.vue',
    ]);
  });

  it('keeps the full path on every row, so a file still opens and saves by its path', () => {
    const rows = fileTreeRows(PATHS, new Set<string>());

    expect(rows.find((row) => row.name === 'BiosScreen.vue')?.path).toBe('components/screens/BiosScreen.vue');
    expect(rows.find((row) => row.name === 'screens')?.path).toBe('components/screens');
  });

  it('hides what a closed folder holds, and marks the folder closed', () => {
    const rows = fileTreeRows(PATHS, new Set<string>(['components/screens']));

    expect(rows.map((row) => row.name)).toEqual(['components', 'screens', 'BSODScreen.vue', 'assets.ts', 'index.vue']);
    expect(rows.find((row) => row.name === 'screens')).toMatchObject({ kind: 'folder', open: false });
    expect(rows.find((row) => row.name === 'components')).toMatchObject({ kind: 'folder', open: true });
  });

  it('a project of top-level files only is a flat list', () => {
    expect(fileTreeRows(['b.ts', 'a.ts'], new Set<string>()).map((row) => [row.name, row.depth])).toEqual([['a.ts', 0], ['b.ts', 0]]);
  });
});

describe('foldersOf', () => {
  it('lists every folder a path sits in, outermost first, so the open file can be revealed', () => {
    expect(foldersOf('components/screens/BiosScreen.vue')).toEqual(['components', 'components/screens']);
    expect(foldersOf('index.vue')).toEqual([]);
  });
});
