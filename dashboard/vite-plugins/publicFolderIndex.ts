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
import { join, normalize } from 'node:path';

import type { Plugin } from 'vite';

// A malformed percent address is no folder: the app shell answers it.
function decoded(path: string): string | undefined {
  try {
    return decodeURIComponent(path);
  } catch {
    return undefined;
  }
}

/** The public file a folder address serves, or undefined when the folder has no index.html. */
export function folderIndexOf(publicDir: string, url: string): string | undefined {
  const path = url.split('?')[0] ?? '';
  if (!path.endsWith('/') || path === '/') return undefined;

  const plain = decoded(path);
  if (plain === undefined) return undefined;

  const relative = normalize(plain).replace(/^[/\\]+/, '');
  if (relative.startsWith('..')) return undefined;

  return existsSync(join(publicDir, relative, 'index.html'))
    ? `${path}index.html`
    : undefined;
}

/** A folder address in public/ (for example /mockups/) serves its index.html instead of the app shell. */
export function publicFolderIndex(): Plugin {
  return {
    name: 'nnz-public-folder-index',
    configureServer(server) {
      const publicDir = server.config.publicDir;
      server.middlewares.use((request, _response, next) => {
        const index = folderIndexOf(publicDir, request.url ?? '');
        if (index) request.url = index;
        next();
      });
    },
  };
}
