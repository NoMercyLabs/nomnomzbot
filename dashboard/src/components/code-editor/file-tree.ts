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

import { compareText } from '@/lib/order';

// The Explorer's tree: the project's flat file paths as nested folder and file rows, the way an IDE shows them.
// Each row keeps its full path; the Explorer shows only the name, indented by depth.

export type FileTreeRow =
  | {
    kind: 'folder';
    name: string;
    path: string;
    depth: number;
    open: boolean;
  } |
  {
    kind: 'file';
    name: string;
    path: string;
    depth: number;
  };

type Folder = { folders: Map<string, Folder>; files: string[] };

function emptyFolder(): Folder {
  return { folders: new Map<string, Folder>(), files: [] };
}

function folderAt(root: Folder, names: readonly string[]): Folder {
  let folder = root;

  for (const name of names) {
    let next = folder.folders.get(name);

    if (!next) {
      next = emptyFolder();
      folder.folders.set(name, next);
    }

    folder = next;
  }

  return folder;
}

function buildTree(paths: readonly string[]): Folder {
  const root = emptyFolder();

  for (const path of paths) {
    const names = path.split('/');
    const fileName = names.pop() ?? path;

    folderAt(root, names).files.push(fileName);
  }

  return root;
}

const byName = (a: string, b: string): number => compareText(a, b);

function joinPath(parent: string, name: string): string {
  return parent === ''
    ? name
    : `${parent}/${name}`;
}

function addRows(
  folder: Folder,
  parent: string,
  depth: number,
  closed: ReadonlySet<string>,
  rows: FileTreeRow[],
): void {
  for (const name of [...folder.folders.keys()].sort(byName)) {
    const path = joinPath(parent, name);
    const open = !closed.has(path);

    rows.push({
      kind: 'folder',
      name,
      path,
      depth,
      open,
    });

    if (open) {
      addRows(folder.folders.get(name) ?? emptyFolder(), path, depth + 1, closed, rows);
    }
  }

  for (const name of [...folder.files].sort(byName)) {
    rows.push({
      kind: 'file',
      name,
      path: joinPath(parent, name),
      depth,
    });
  }
}

/** The rows the Explorer shows: folders first, then files, each level by name; a closed folder hides what it holds. */
export function fileTreeRows(paths: readonly string[], closed: ReadonlySet<string>): FileTreeRow[] {
  const rows: FileTreeRow[] = [];

  addRows(buildTree(paths), '', 0, closed, rows);

  return rows;
}

/** Every folder a path sits in, outermost first: the folders to open so that file shows. */
export function foldersOf(path: string): string[] {
  const names = path.split('/').slice(0, -1);

  return names.map((_, index) => names.slice(0, index + 1).join('/'));
}
