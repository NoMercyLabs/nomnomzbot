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

import { fix, lint } from '../strict-lint/strict-lint.js';

const CASES = [
  [
    'tabs in the script, the template and the style of a Vue file',
    'index.vue',
    '<script setup lang="ts">\nfunction go() {\n\treturn 1;\n}\n</script>\n\n<template>\n\t<p @click="go" />\n</template>\n\n<style scoped>\np {\n\tcolor:\tred;\n}\n</style>\n',
    '<script setup lang="ts">\nfunction go() {\n  return 1;\n}\n</script>\n\n<template>\n  <p @click="go" />\n</template>\n\n<style scoped>\np {\n  color:  red;\n}\n</style>\n',
  ],
  ['a tab before spaces', 'one.ts', 'if (one) {\n\t  two();\n}\n', 'if (one) {\n  two();\n}\n'],
  ['&& before ||', 'one.ts', 'go(one && two || three);\n', 'go((one && two) || three);\n'],
  ['&& after ||', 'one.ts', 'go(one || two && three);\n', 'go(one || (two && three));\n'],
  [
    '&& with parentheses of its own inside',
    'one.ts',
    'go(one && (two || three) || four);\n',
    'go((one && (two || three)) || four);\n',
  ],
  [
    '&& on both sides of ||',
    'one.ts',
    'go(one && two || three && four);\n',
    'go((one && two) || (three && four));\n',
  ],
] as const;

describe('the fixes of the strict rules', () => {
  it.each(CASES)('fix %s', (_name, path, code, expected) => {
    expect(fix(code, path)).toBe(expected);
    expect(lint(expected, path)).toEqual([]);
  });

  it('leave a tab inside a text alone, because the text would say something else', () => {
    const code = 'go(\'one\ttwo\', `a\n\tb`);\n';

    expect(fix(code, 'one.ts')).toBe(code);
  });
});
