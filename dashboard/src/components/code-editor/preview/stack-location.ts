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

import type { EditorFiles } from '@/composables/useEditorBridge';
import type { SourceMap } from './source-map';

/** Where the last rendered document put the author's code (server preview.js lastRender and vueMaps). */
export type RenderedLayout = {
  entry: string;
  lineOffset: number;
  bundleMap: SourceMap | null;
  vueMaps: ReadonlyMap<string, SourceMap>;
};

export type FileLine = {
  file: string;
  line: number;
};

// A frame of a srcdoc document: `about:srcdoc:12:34`.
const SRCDOC_POSITION = /srcdoc:(\d+):(\d+)/;

// esbuild names a file of the in-memory file system with this namespace prefix.
export const VFS_PREFIX = /^.*nnzvfs:/;

function bundledLine(
  layout: RenderedLayout,
  files: EditorFiles,
  line: number,
  column: number,
): FileLine | null {
  const position = layout.bundleMap?.lookup(line, column);
  const file = position?.source.replace(VFS_PREFIX, '');

  if (!position || !file || !(file in files))
    return null;

  const original = layout.vueMaps.get(file)?.lookup(position.line, position.column);

  return { file, line: original?.line ?? position.line };
}

/** The first stack frame of the widget document that lands in one of the author's own files. */
export function locateInStack(
  stack: string,
  layout: RenderedLayout,
  files: EditorFiles,
): FileLine | null {
  for (const text of stack.split('\n')) {
    const match = SRCDOC_POSITION.exec(text);

    if (!match) continue;

    const line = Number(match[1]) - layout.lineOffset;

    if (line < 1) continue;

    if (!layout.bundleMap)
      return { file: layout.entry, line };

    const found = bundledLine(layout, files, line, Number(match[2]) - 1);

    if (found)
      return found;
  }

  return null;
}

export function formatFileLine(where: FileLine | null): string {
  return where
    ? `${where.file}:${where.line}`
    : '';
}
