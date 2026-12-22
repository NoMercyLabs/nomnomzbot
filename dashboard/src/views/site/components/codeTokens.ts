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

// Code on the public pages, colored as the bot's own editor colors it in its One Dark palette (Stoney, 2026-12-22:
// "I want the code snippets to also have syntax highlighting. And I prefer to be one dark"). The grammar, the syntax
// kinds and the palette are the editor's; only the page that shows them differs. The highlighter loads on first
// use; until then the code shows in the plain text color.
import type { HighlighterCore, ThemeRegistration } from '@shikijs/core';
import { type MaybeRefOrGetter, shallowRef, toValue, watchEffect } from 'vue';

import { EDITOR_PALETTES } from '@/components/code-editor/monaco/editor-palettes';
import { SYNTAX_KINDS } from '@/components/code-editor/monaco/syntax-scopes';

export type CodeToken = { text: string; color?: string };
export type CodeLanguage = 'vue' | 'typescript';

const palette = EDITOR_PALETTES['one-dark'].colors;

// The panel a snippet stands on and its plain text. The panel is the dashboard's own dark card, not One Dark's
// gray-blue (Stoney, 2026-12-22: "the background of the code snippet matches the design of the app").
export const CODE_COLORS = { background: 'var(--brand-code)', text: palette['--card-foreground'] };

const theme = {
  name: 'nnz-one-dark',
  type: 'dark',
  fg: CODE_COLORS.text,
  bg: palette['--card'],
  settings: SYNTAX_KINDS.map((kind) => ({
    scope: [...kind.scopes],
    settings: { foreground: palette[kind.token] },
  })),
} as const satisfies ThemeRegistration;

let loading: Promise<HighlighterCore> | undefined;

// One highlighter for the whole page. The Vue grammar brings TypeScript, HTML and CSS with it.
function highlighter(): Promise<HighlighterCore> {
  loading ??= Promise.all([import('@shikijs/core'), import('@shikijs/engine-javascript')])
    .then(([core, engine]) => core.createHighlighterCore({
      themes: [theme],
      langs: [import('@shikijs/langs/vue')],
      engine: engine.createJavaScriptRegexEngine(),
    }));

  return loading;
}

function plain(code: string): CodeToken[][] {
  return code.split('\n').map((line) => [{ text: line }]);
}

// The code as lines of colored pieces. It follows `code` when that changes.
export function useCodeTokens(code: MaybeRefOrGetter<string>, lang: CodeLanguage) {
  const first = toValue(code);
  const lines = shallowRef(plain(first));

  watchEffect(async () => {
    const text = toValue(code);

    lines.value = plain(text);

    const shiki = await highlighter();
    const tokens = shiki.codeToTokensBase(text, { lang, theme: theme.name });

    // A newer text may have arrived while the highlighter loaded.
    if (toValue(code) === text) {
      lines.value = tokens.map((line) =>
        line.map((token) => ({ text: token.content, color: token.color })));
    }
  });

  return lines;
}
