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

import type { LanguageServiceHost } from 'typescript';
import type { EditorContext } from '../editor-languages';

const PACKAGES = '/node_modules';

// What the bot can build; the rest of node_modules only holds types.
const IMPORTABLE = {
  script: ['@lib'],
  widget: ['@lib', '@vueuse', 'vue'],
} as const satisfies Record<EditorContext, readonly string[]>;

// The files of a library are its own business: an import ends at its name.
const INSIDE_LIBRARY = /^\/node_modules\/@lib\/[^/]/;

type Folders = Pick<LanguageServiceHost, 'directoryExists' | 'readDirectory' | 'getDirectories'>;

function withoutEndSlash(folder: string): string {
  return folder.replace(/\/+$/, '');
}

/**
 * Lets an import list the files of the project and the shared libraries. They are open models, so the worker's file
 * system does not know them: without this, `import x from './` and `'@lib/` have no suggestions.
 */
export function listOpenFiles(
  host: Folders,
  context: EditorContext,
  openPaths: () => string[],
): void {
  const directoryExists = host.directoryExists?.bind(host);
  const readDirectory = host.readDirectory?.bind(host);
  const getDirectories = host.getDirectories?.bind(host);

  const inFolder = (folder: string): string[] => {
    const prefix = `${withoutEndSlash(folder)}/`;

    return openPaths()
      .filter((path) => path.startsWith(prefix))
      .map((path) => path.slice(prefix.length));
  };

  host.directoryExists = (folder) =>
    (directoryExists?.(folder) ?? false) || inFolder(folder).length > 0;

  host.readDirectory = (folder, extensions = [], ...rest) => {
    if (INSIDE_LIBRARY.test(folder)) {
      return [];
    }

    const known = readDirectory?.(folder, extensions, ...rest) ?? [];
    const open = inFolder(folder)
      .filter((path) => !path.includes('/') && [...extensions, '.vue'].some((extension) => path.endsWith(extension)))
      .map((path) => `${withoutEndSlash(folder)}/${path}`);

    return [...new Set(known.concat(open))];
  };

  host.getDirectories = (folder) => {
    if (INSIDE_LIBRARY.test(folder)) {
      return [];
    }

    const known = getDirectories?.(folder) ?? [];
    const open = inFolder(folder)
      .filter((path) => path.includes('/'))
      .map((path) => path.slice(0, path.indexOf('/')));
    const names = [...new Set(known.concat(open))];
    const place = withoutEndSlash(folder);

    if (place === '') {
      return names.filter((name) => name !== 'node_modules' && name !== 'sdk');
    }

    if (place === PACKAGES) {
      return names.filter((name) => IMPORTABLE[context].some((allowed) => allowed === name));
    }

    return place === `${PACKAGES}/@vueuse`
      ? ['core']
      : names;
  };
}
