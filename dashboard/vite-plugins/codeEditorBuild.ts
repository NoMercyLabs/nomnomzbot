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

import { join } from 'node:path';

import type { Alias, Plugin } from 'vite';

import { esmInsteadOfUmd } from './esmInsteadOfUmd';
import { strictLint } from './strictLint';

// What a build needs to bundle the code editor. The dashboard build holds the editor, and so does the public
// site: its live feature pages are the real dashboard pages. Both configs take the parts from here, so a new
// need of the editor reaches both (2026-12-22: the site build failed on GitHub Pages without them).

// The plugins, for the page and again for its workers: a worker is built apart from the page.
export function codeEditorPlugins(): Plugin[] {
  return [esmInsteadOfUmd(), strictLint()];
}

export const codeEditorAliases: Alias[] = [
  // monaco-vim's browser build is a UMD file that calls require(); its ES module build is the one to load.
  // Its exports map hides that file, so the alias names it by path.
  {
    find: /^monaco-vim$/,
    replacement: join(import.meta.dirname, '../node_modules/monaco-vim/dist/index.mjs'),
  },
  // monaco-vim asks for the old deep paths ("monaco-editor/esm/vs/editor/editor.api"); monaco-editor 0.58
  // exports them as "monaco-editor/editor/editor.api.js", the same module the editor itself loads.
  { find: /^monaco-editor\/esm\/vs\/(.+?)(?:\.js)?$/, replacement: 'monaco-editor/$1.js' },
];
