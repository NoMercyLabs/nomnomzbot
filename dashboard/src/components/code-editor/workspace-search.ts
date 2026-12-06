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

// Search in files: every match of a term across the workspace's open models, grouped by file in file order (the
// server editor's Search view, restored 2026-12-06). It reads the live models, so unsaved edits are searched too.
import type * as monaco from 'monaco-editor/editor/editor.api.js';

export type SearchHit = {
  line: number;
  column: number;
  // The line's text, trimmed, for the result row.
  text: string;
};

export type FileHits = {
  path: string;
  hits: SearchHit[];
};

// More hits than this in one file stop the search there; the row says the list is cut.
export const HITS_PER_FILE = 200;

export function searchWorkspace(
  paths: readonly string[],
  modelOf: (path: string) => monaco.editor.ITextModel | undefined,
  term: string,
  matchCase: boolean,
): FileHits[] {
  if (term === '')
    return [];

  return paths.flatMap((path) => {
    const model = modelOf(path);

    if (model === undefined)
      return [];

    const hits = model
      .findMatches(term, false, false, matchCase, null, false, HITS_PER_FILE)
      .map((match) => ({
        line: match.range.startLineNumber,
        column: match.range.startColumn,
        text: model.getLineContent(match.range.startLineNumber).trim(),
      }));

    return hits.length > 0
      ? [{ path, hits }]
      : [];
  });
}
