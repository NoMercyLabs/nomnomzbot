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

import { libraryFiles } from '../library-files';

function shimOf(source: string): string | undefined {
  const library = {
    slug: 'tools',
    name: 'Tools',
    entry: 'index.ts',
    files: { 'index.ts': source },
  };

  return libraryFiles([library])['@lib/tools/index.ts'];
}

describe('the default export of a library', () => {
  it('is passed on when the code has one', () => {
    expect(shimOf('const site = "https://nomnomz.bot"; export default site;')).toContain('export { default }');
  });

  it.each([
    '// No export default here.\nexport const a = 1;',
    '/* export default */ export const a = 1;',
    'export const a = "export default";',
  ])('is not made up from a comment or a text: %s', (source) => {
    expect(shimOf(source)).toBe('export * from \'./__lib/index\';\n');
  });
});
