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

import { existsSync } from 'node:fs';

import type { Plugin } from 'vite';

const UMD = '/lib/umd/';
const ESM = '/lib/esm/';

/**
 * The language services behind the code editor (CSS, HTML, JSON) ship every file twice. A require() gets the UMD
 * one, which hands `require` itself around, and a browser has none: the type checks crashed on the live site while
 * the dev server was fine (2026-12-08). This picks the ES module of the same file.
 */
export function esmInsteadOfUmd(): Plugin {
  return {
    name: 'nnz:esm-instead-of-umd',
    apply: 'build',
    enforce: 'pre',
    async resolveId(source, importer, options) {
      const found = await this.resolve(source, importer, { ...options, skipSelf: true });
      const twin = found?.id.replace(UMD, ESM);

      return found && twin !== undefined && twin !== found.id && existsSync(twin)
        ? { ...found, id: twin }
        : undefined;
    },
  };
}
