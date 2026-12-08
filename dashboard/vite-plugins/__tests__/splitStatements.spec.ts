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

import stylistic from '@stylistic/eslint-plugin';
import { Linter } from 'eslint';
import { describe, expect, it } from 'vitest';

import { splitStatements } from '../strict-lint/split-statements.js';

const RULE = 'max-statements-per-line';

const config = {
  plugins: { own: { rules: { [RULE]: splitStatements(stylistic.rules[RULE]) } } },
  rules: { [`own/${RULE}`]: 'error' },
} as Linter.Config;

const CASES = [
  [
    'an if with an else',
    '  if (known !== null) { pool = SCENES; targetName = known.displayName; } else { pool = UNKNOWN; }',
    '  if (known !== null) {\n    pool = SCENES;\n    targetName = known.displayName;\n  } else {\n    pool = UNKNOWN;\n  }',
  ],
  [
    'an else if',
    'if (a) { b(); c(); } else if (d) { e(); } else { f(); }',
    'if (a) {\n  b();\n  c();\n} else if (d) {\n  e();\n} else {\n  f();\n}',
  ],
  ['two statements on a line', 'a(); b();\nc();', 'a();\nb();\nc();'],
  ['a function in a constant', 'const run = () => { a(); };', 'const run = () => {\n  a();\n};'],
  ['a try with a catch', 'try { a(); b(); } catch { c(); }', 'try {\n  a();\n  b();\n} catch {\n  c();\n}'],
  [
    'a case',
    'switch (a) {\n  case 1: b(); break;\n}',
    'switch (a) {\n  case 1:\n    b();\n    break;\n}',
  ],
  ['a comment between two statements', 'a(); /* why */ b();', 'a(); /* why */\nb();'],
  ['a loop', 'for (const a of b) { c(a); d(a); }', 'for (const a of b) {\n  c(a);\n  d(a);\n}'],
] as const;

describe('the fix for more than one statement on a line', () => {
  it.each(CASES)('splits %s', (_name, code, expected) => {
    const { output, messages } = new Linter().verifyAndFix(code, config);

    expect(output).toBe(expected);
    expect(messages).toEqual([]);
  });
});
