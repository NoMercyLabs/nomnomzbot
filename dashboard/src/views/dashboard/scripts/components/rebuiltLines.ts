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

import type { LibraryRebuild } from '@/api/codeScripts';

type Say = (key: string, named: Record<string, string>) => string;

// The users of a library that do not build with its new code. They keep their old build.
export function brokenLines(rebuilt: readonly LibraryRebuild[], t: Say): string[] {
  return rebuilt
    .filter((user) => user.error !== null)
    .map((user) => t('dashboard.scripts.library.broken', {
      name: user.name,
      message: user.error ?? '',
    }));
}

// What a saved library did to the scripts and widgets that use it: who has the new code, and who does not.
export function rebuiltLines(rebuilt: readonly LibraryRebuild[], t: Say): string[] {
  const updated = rebuilt.filter((user) => user.error === null);
  const names = updated.map((user) => user.name).join(', ');
  const broken = brokenLines(rebuilt, t);

  return names === ''
    ? broken
    : [t('dashboard.scripts.library.updated', { names }), ...broken];
}
