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

// How each language writes a comment, pairs its brackets and indents a new line: Monaco's own rules.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { conf as styleRules } from 'monaco-editor/languages/definitions/css/css.js';
import { conf as markupRules } from 'monaco-editor/languages/definitions/html/html.js';
import { conf as scriptRules } from 'monaco-editor/languages/definitions/typescript/typescript.js';

// A typed bracket or quote goes around the selected text, the same ones in every language. Stoney 2026-12-08:
// "pressing ( on a selection removes the text instead of wrapping it".
const surroundingPairs = [
  { open: '(', close: ')' },
  { open: '[', close: ']' },
  { open: '{', close: '}' },
  { open: '<', close: '>' },
  { open: '"', close: '"' },
  { open: '\'', close: '\'' },
  { open: '`', close: '`' },
] as const satisfies readonly monaco.languages.IAutoClosingPair[];

function withWrapping(
  rules: monaco.languages.LanguageConfiguration,
): monaco.languages.LanguageConfiguration {
  return { ...rules, surroundingPairs: [...surroundingPairs] };
}

const BLOCK_RULES = {
  script: withWrapping(scriptRules),
  template: withWrapping(markupRules),
  style: withWrapping(styleRules),
} as const satisfies Record<string, monaco.languages.LanguageConfiguration>;

type Block = keyof typeof BLOCK_RULES;

const BLOCK_START = /^<(script|template|style)\b/;

export function registerLanguageRules(): void {
  monaco.languages.setLanguageConfiguration('typescript', BLOCK_RULES.script);
  monaco.languages.setLanguageConfiguration('javascript', BLOCK_RULES.script);
  monaco.languages.setLanguageConfiguration('css', BLOCK_RULES.style);
  monaco.languages.setLanguageConfiguration('html', BLOCK_RULES.template);
}

/** The block of a Vue file that holds a line. The blocks' own tags start at the edge of the file. */
export function blockAt(lines: readonly string[], lineNumber: number): Block {
  const start = lines
    .slice(0, lineNumber)
    .reverse()
    .map((line) => BLOCK_START.exec(line)?.[1])
    .find((name) => name !== undefined);

  return start === 'script' || start === 'style'
    ? start
    : 'template';
}

/** A Vue file holds three languages and Monaco keeps one set of rules per file kind, so it follows the cursor. */
export function followVueBlock(editor: monaco.editor.ICodeEditor) {
  let current: Block | undefined;
  let rules: monaco.IDisposable | undefined;

  function follow(): void {
    const model = editor.getModel();
    const position = editor.getPosition();

    if (model?.getLanguageId() !== 'vue' || !position) return;

    const block = blockAt(model.getLinesContent(), position.lineNumber);

    if (block === current) return;

    rules?.dispose();
    rules = monaco.languages.setLanguageConfiguration('vue', BLOCK_RULES[block]);
    current = block;
  }

  const listeners = [
    editor.onDidChangeCursorPosition(follow),
    editor.onDidChangeModel(follow),
  ];

  follow();

  return {
    dispose() {
      listeners.forEach((listener) => listener.dispose());
      rules?.dispose();
    },
  } as const satisfies monaco.IDisposable;
}
