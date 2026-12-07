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

import type { languages } from 'monaco-editor';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { loadSyntaxHighlighting } from '../monaco/syntax-highlighting';

type Provider = languages.TokensProvider;

const { providers } = vi.hoisted(() => ({ providers: new Map<string, Provider>() }));

vi.mock('monaco-editor/editor/editor.api.js', () => {
  const known: Array<{ id: string }> = [];

  return {
    editor: {
      defineTheme: vi.fn<() => void>(),
      setTheme: vi.fn<() => void>(),
      create: vi.fn<() => void>(),
    },
    languages: {
      getLanguages: () => known,
      register: (language: { id: string }) => known.push(language),
      setTokensProvider: (id: string, provider: Provider) => providers.set(id, provider),
    },
  };
});

describe('code colors', () => {
  afterEach(() => vi.restoreAllMocks());

  it('colors the code after a script tag right on a computer that is very slow', async () => {
    await loadSyntaxHighlighting('test-theme');
    const vue = providers.get('vue')!;

    // Every look at the clock is a second later, so any time limit per line is always over.
    let now = Date.now();

    vi.spyOn(Date, 'now').mockImplementation(() => (now += 1000));

    const tag = vue.tokenize('<script setup lang="ts">', vue.getInitialState());
    const code = 'import { ref } from \'vue\';';
    const { tokens } = vue.tokenize(code, tag.endState);

    function kindOf(word: string) {
      const at = code.indexOf(word);

      return tokens.filter((token) => token.startIndex <= at).at(-1)?.scopes;
    }

    expect(kindOf('import')).toBe('keyword');
    expect(kindOf('from')).toBe('keyword');
    expect(kindOf('vue')).toBe('string');
  });
});
