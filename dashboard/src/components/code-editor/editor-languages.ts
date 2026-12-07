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

/** Where the code runs: a script in the sandbox (no DOM), or a widget in a web page. */
export type EditorContext = 'script' | 'widget';

/** The project kinds the host opens the editor with. */
export type EditorLanguage = 'script' | 'vanilla-js' | 'vanilla-ts' | 'vue';

/** The Monaco languages of the project files: the Volar worker checks the first three, Shiki colors all six. */
export type MonacoLanguageId = 'vue' | 'typescript' | 'javascript' | 'css' | 'html' | 'json' | 'plaintext';

const LANGUAGE_BY_EXTENSION = {
  ts: 'typescript',
  tsx: 'typescript',
  mts: 'typescript',
  js: 'javascript',
  jsx: 'javascript',
  mjs: 'javascript',
  cjs: 'javascript',
  vue: 'vue',
  css: 'css',
  html: 'html',
  json: 'json',
} as const satisfies Record<string, MonacoLanguageId>;

/** The code files the Add files dialog offers. */
export const CODE_ACCEPT = Object.keys(LANGUAGE_BY_EXTENSION)
  .map((extension) => `.${extension}`)
  .join(',');

function isKnownExtension(extension: string): extension is keyof typeof LANGUAGE_BY_EXTENSION {
  return Object.hasOwn(LANGUAGE_BY_EXTENSION, extension);
}

// As in editor.js: only a script is the sandbox; every other kind is a widget.
export function contextOf(language: string): EditorContext {
  return language === 'script'
    ? 'script'
    : 'widget';
}

export function monacoLanguageOf(path: string): MonacoLanguageId {
  const extension = path.slice(path.lastIndexOf('.') + 1).toLowerCase();

  return isKnownExtension(extension)
    ? LANGUAGE_BY_EXTENSION[extension]
    : 'plaintext';
}
