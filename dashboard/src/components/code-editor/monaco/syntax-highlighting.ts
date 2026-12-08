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

import type { LanguageRegistration, ThemeRegistration } from '@shikijs/core';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { registerEmmet } from './emmet';
import { registerLanguageRules } from './language-rules';
import { SYNTAX_KINDS } from './syntax-scopes';

// Every file kind the editor opens. The Vue grammar brings the other five grammars with it.
const LANGUAGES = [
  { id: 'vue', extensions: ['.vue'] },
  { id: 'typescript', extensions: ['.ts', '.tsx', '.mts'] },
  { id: 'javascript', extensions: ['.js', '.jsx', '.mjs', '.cjs'] },
  { id: 'css', extensions: ['.css'] },
  { id: 'html', extensions: ['.html'] },
  { id: 'json', extensions: ['.json'] },
] as const satisfies ReadonlyArray<{ id: string; extensions: readonly string[] }>;

const OLD_VUE_SCOPE = 'source.vue';
const VUE_SCOPE = 'text.html.vue';
const HEX = 16;
const HEX_DIGITS = 6;

// A stand-in color, never painted: Shiki tells the kinds apart by color, and useMonacoTheme paints each kind
// with its dashboard token. Index 0 is plain code text.
function standIn(index: number): string {
  return `#${index.toString(HEX).padStart(HEX_DIGITS, '0')}`;
}

function scopeTheme(name: string) {
  return {
    name,
    type: 'dark',
    fg: standIn(0),
    bg: standIn(0),
    settings: SYNTAX_KINDS.map((kind, index) => ({
      scope: [...kind.scopes],
      settings: { foreground: standIn(index + 1) },
    })),
  } as const satisfies ThemeRegistration;
}

function registerLanguages(): void {
  const known = new Set(monaco.languages.getLanguages().map((language) => language.id));

  LANGUAGES
    .filter((language) => !known.has(language.id))
    .forEach((language) => monaco.languages.register({
      id: language.id,
      extensions: [...language.extensions],
    }));
}

// The grammars for `:style="…"`, `{{ … }}` and `v-bind()` still ask for the Vue grammar by its old name, so
// without this their code has no colors.
function withVueParts(grammars: { default: LanguageRegistration[] }): LanguageRegistration[] {
  return grammars.default.map((grammar) =>
    grammar.injectTo?.includes(OLD_VUE_SCOPE)
      ? { ...grammar, injectTo: [...grammar.injectTo, VUE_SCOPE] }
      : grammar);
}

async function tokenize(themeName: string): Promise<void> {
  const [core, engine, adapter] = await Promise.all([
    import('@shikijs/core'),
    import('@shikijs/engine-javascript'),
    import('@shikijs/monaco'),
  ]);
  const { createHighlighterCore } = core;
  const { createJavaScriptRegexEngine } = engine;
  const { shikiToMonaco } = adapter;
  const highlighter = await createHighlighterCore({
    themes: [scopeTheme(themeName)],
    langs: [import('@shikijs/langs/vue').then(withVueParts)],
    engine: createJavaScriptRegexEngine(),
  });

  // 0 = no time limit per line. A line cut off halfway gives every line below it the wrong colors, and a slow
  // computer reaches Shiki's 500 ms on the first lines, while the grammars warm up.
  shikiToMonaco(highlighter, monaco, { tokenizeTimeLimit: 0 });
}

let loading: Promise<void> | undefined;

/**
 * Registers the editor's languages now, so a model made next gets its language, then loads the grammars.
 * Once they are in, the theme named `themeName` must be defined again: Shiki defines its own under that name.
 */
export function loadSyntaxHighlighting(themeName: string): Promise<void> {
  if (!loading) {
    registerLanguages();
    registerLanguageRules();
    registerEmmet();
    loading = tokenize(themeName);
  }

  return loading;
}
