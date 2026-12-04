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

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SYNTAX_KINDS } from '../monaco/syntax-scopes';

const TOKENS = readFileSync(resolve(__dirname, '../../../styles/tokens.css'), 'utf8');
const DARK_BLOCK = /^:root \{([\s\S]*?)^\}/m;
const LIGHT_BLOCK = /^:root\.light \{([\s\S]*?)^\}/m;
const DECLARATION = /^\s*(--[\w-]+):\s*([^;]+);/gm;

function declarations(block: RegExp): Map<string, string> {
  const body = block.exec(TOKENS)?.[1] ?? '';

  return new Map([...body.matchAll(DECLARATION)].map((match) => [match[1] ?? '', match[2] ?? '']));
}

const THEMES = { dark: declarations(DARK_BLOCK), light: declarations(LIGHT_BLOCK) } as const;

describe('syntax kinds', () => {
  for (const [theme, values] of Object.entries(THEMES)) {
    it(`paint every kind with a ${theme} token that is a color`, () => {
      const missing = SYNTAX_KINDS.filter((kind) => !values.get(kind.token)?.startsWith('oklch('));

      expect(missing.map((kind) => kind.token)).toEqual([]);
    });
  }

  it('give each syntax token its own color in each theme', () => {
    for (const values of Object.values(THEMES)) {
      const colors = SYNTAX_KINDS
        .filter((kind) => kind.token.startsWith('--syntax-'))
        .map((kind) => values.get(kind.token));

      expect(new Set(colors).size).toBe(colors.length);
    }
  });

  it('cover a scope once only', () => {
    const scopes = SYNTAX_KINDS.flatMap((kind) => [...kind.scopes]);

    expect(new Set(scopes).size).toBe(scopes.length);
  });
});
