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

import type { FileSystem } from '@volar/monaco/worker';
import type { URI } from 'vscode-uri';

// Volar's FileType values. The enum itself is not importable at runtime through its CJS re-export.
const FileType = { File: 1, Directory: 2 } as const satisfies Record<string, number>;

type FileKind = (typeof FileType)[keyof typeof FileType];

const TS_LIB_DIR = '/node_modules/typescript/lib';

const tsLibs = import.meta.glob<string>(
  [
    '/node_modules/typescript/lib/lib.es5.d.ts',
    '/node_modules/typescript/lib/lib.es20*.d.ts',
    '/node_modules/typescript/lib/lib.esnext*.d.ts',
    '/node_modules/typescript/lib/lib.dom*.d.ts',
    '/node_modules/typescript/lib/lib.decorators*.d.ts',
  ],
  {
    eager: true,
    query: '?raw',
    import: 'default',
  },
);

function baseNameOf(path: string): string {
  return path.slice(path.lastIndexOf('/') + 1);
}

function parentOf(path: string): string {
  return path.slice(0, path.lastIndexOf('/')) || '/';
}

/** A synchronous in-memory file system: the TypeScript lib files plus the given virtual files. */
export function createMemoryFileSystem(virtualFiles: Readonly<Record<string, string>>) {
  const files = new Map<string, string>(Object.entries(virtualFiles));

  for (const [path, text] of Object.entries(tsLibs)) {
    files.set(`${TS_LIB_DIR}/${baseNameOf(path)}`, text);
  }

  const directories = new Set<string>(['/']);

  for (const path of files.keys()) {
    for (let dir = parentOf(path); !directories.has(dir); dir = parentOf(dir)) {
      directories.add(dir);
    }
  }

  const time = Date.now();

  return {
    stat(uri: URI) {
      const text = files.get(uri.path);

      if (text !== undefined) {
        return {
          type: FileType.File,
          ctime: time,
          mtime: time,
          size: text.length,
        };
      }

      if (directories.has(uri.path)) {
        return {
          type: FileType.Directory,
          ctime: time,
          mtime: time,
          size: 0,
        };
      }

      return undefined;
    },
    readFile(uri: URI) {
      return files.get(uri.path);
    },
    readDirectory(uri: URI) {
      const prefix = uri.path === '/'
        ? '/'
        : `${uri.path}/`;
      const entries = new Map<string, FileKind>();

      for (const path of files.keys()) {
        if (path.startsWith(prefix) && parentOf(path) === uri.path) {
          entries.set(path.slice(prefix.length), FileType.File);
        }
      }

      for (const dir of directories) {
        if (dir !== uri.path && dir.startsWith(prefix) && parentOf(dir) === uri.path) {
          entries.set(dir.slice(prefix.length), FileType.Directory);
        }
      }

      return [...entries];
    },
  } as const satisfies FileSystem;
}
