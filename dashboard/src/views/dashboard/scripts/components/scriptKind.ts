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

import { LIBRARY_PREFIX, librarySlug } from '@/components/code-editor/library-files';

export const SCRIPT_KINDS = ['script', 'library'] as const;

export type ScriptKind = (typeof SCRIPT_KINDS)[number];

// A library never runs; other code imports it.
export function isLibrary(script: { kind: string } | undefined): boolean {
  return script?.kind === 'library';
}

// What code writes after `from` to use a library.
export function libraryImport(name: string): string {
  return `${LIBRARY_PREFIX}${librarySlug(name)}`;
}

export function libraryImportLine(name: string): string {
  return `import { … } from '${libraryImport(name)}';`;
}
