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

import type * as monaco from 'monaco-editor/editor/editor.api.js';
import { linesDiffComputers } from 'monaco-editor/editor/common/diff/linesDiffComputers.js';

const LINE_BREAK = /\r\n|\r|\n/;

const COMPARE = {
  ignoreTrimWhitespace: false,
  maxComputationTimeMs: 500,
  computeMoves: false,
} as const;

function textIn(lines: readonly string[], range: monaco.IRange): string {
  const part = lines.slice(range.startLineNumber - 1, range.endLineNumber);

  part.push((part.pop() ?? '').slice(0, range.endColumn - 1));
  part[0] = (part[0] ?? '').slice(range.startColumn - 1);

  return part.join('\n');
}

/**
 * The edits that turn one text into another and touch only what differs, so the cursors, the folds and the scroll
 * place stay where they are.
 */
export function smallEdits(
  before: string,
  after: string,
): monaco.editor.IIdentifiedSingleEditOperation[] {
  const lines = after.split(LINE_BREAK);
  const { changes } = linesDiffComputers.getDefault()
    .computeDiff(before.split(LINE_BREAK), lines, COMPARE);

  return changes
    .flatMap((change) => change.innerChanges ?? [])
    .map(({ originalRange, modifiedRange }) => ({
      range: originalRange,
      text: textIn(lines, modifiedRange),
    }));
}
