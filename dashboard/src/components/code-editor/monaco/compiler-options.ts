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

import ts from 'typescript';
import type { EditorContext } from '../editor-languages';

const SHARED_OPTIONS = {
  target: ts.ScriptTarget.ESNext,
  module: ts.ModuleKind.ESNext,
  moduleResolution: ts.ModuleResolutionKind.Node10,
  jsx: ts.JsxEmit.Preserve,
  allowJs: true,
  checkJs: true,
  allowNonTsExtensions: true,
  noEmit: true,
  skipLibCheck: true,
  strict: true,
  noImplicitReturns: true,
  noFallthroughCasesInSwitch: true,
  // The server builds with esbuild, one file at a time: flag what a per-file transpile cannot do.
  isolatedModules: true,
  esModuleInterop: true,
  resolveJsonModule: true,
} as const satisfies ts.CompilerOptions;

// A script runs in the sandbox, which has no DOM; a widget is a web page and has one.
const LIBS = {
  script: ['lib.esnext.d.ts'],
  widget: [
    'lib.esnext.d.ts',
    'lib.dom.d.ts',
    'lib.dom.iterable.d.ts',
    'lib.dom.asynciterable.d.ts',
  ],
} as const satisfies Record<EditorContext, readonly string[]>;

/** The compiler options of the server editor (editor.js configureLanguageServices), per context. */
export function compilerOptionsFor(context: EditorContext): ts.CompilerOptions {
  return { ...SHARED_OPTIONS, lib: [...LIBS[context]] };
}
