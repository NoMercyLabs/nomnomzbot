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

// Built by vite-plugins/strictLint.ts.
declare module 'virtual:strict-lint' {
  import type { Linter } from 'eslint';

  /** What the strict rules say about a file; the path's ending picks the rules. */
  export function lint(code: string, path: string): Linter.LintMessage[];

  /** The file after every automatic fix. */
  export function fix(code: string, path: string): string;
}
