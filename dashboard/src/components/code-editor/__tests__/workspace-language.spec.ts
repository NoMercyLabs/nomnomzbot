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

import { libraryDeclarations } from '../workspace-language';

// The editor resolves `@lib/<slug>` the way the bot's bundler does (ScriptLibraryResolver): the library's
// files, and a shim that is its entry file.
describe('libraryDeclarations', () => {
  it('puts each library under node_modules/@lib/<slug> with a shim that re-exports its entry', () => {
    const files = libraryDeclarations([{
      slug: 'my-greetings',
      entry: 'src/main.ts',
      files: { 'src/main.ts': 'export const a = 1;', 'src/words.ts': 'export const b = 2;' },
    }]);

    expect(files).toEqual({
      '/node_modules/@lib/my-greetings/__lib/src/main.ts': 'export const a = 1;',
      '/node_modules/@lib/my-greetings/__lib/src/words.ts': 'export const b = 2;',
      '/node_modules/@lib/my-greetings/index.ts': 'export * from \'./__lib/src/main\';\n',
    });
  });

  it('re-exports the default export too when the entry has one', () => {
    const files = libraryDeclarations([{
      slug: 'shout',
      entry: 'index.ts',
      files: { 'index.ts': 'export default function shout() {}' },
    }]);

    expect(files['/node_modules/@lib/shout/index.ts']).toBe(
      'export * from \'./__lib/index\';\nexport { default } from \'./__lib/index\';\n',
    );
  });

  it('gives nothing without libraries', () => {
    expect(libraryDeclarations([])).toEqual({});
  });
});
