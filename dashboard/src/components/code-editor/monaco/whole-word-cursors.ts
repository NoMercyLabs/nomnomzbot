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

type FindController = monaco.editor.IEditorContribution;

type MultiCursors = monaco.editor.IEditorContribution & {
  getSession: (find: FindController) => object | null;
  addSelectionToNextFindMatch: (find: FindController) => void;
  selectAll: (find: FindController) => void;
};

const MULTI_CURSORS = 'editor.contrib.multiCursorController';

// The start of the one selection there is, when that is exactly one word.
function selectedWordStart(editor: monaco.editor.ICodeEditor): monaco.Position | undefined {
  const [selection, ...others] = editor.getSelections() ?? [];

  if (!selection || selection.isEmpty() || others.length > 0 || !editor.hasTextFocus())
    return undefined;

  const start = selection.getStartPosition();
  const word = editor.getModel()?.getWordAtPosition(start);
  const isWord = selection.startLineNumber === selection.endLineNumber &&
    word?.startColumn === selection.startColumn &&
    word.endColumn === selection.endColumn;

  return isWord
    ? start
    : undefined;
}

/**
 * "Add the next one" (Ctrl+D) and "select all" keep to whole words when a whole word is selected. Monaco does that
 * only from a cursor without a selection, so they start from there.
 */
export function keepToWholeWords(editor: monaco.editor.ICodeEditor): void {
  const cursors = editor.getContribution<MultiCursors>(MULTI_CURSORS);

  if (!cursors) return;

  const addNext = cursors.addSelectionToNextFindMatch.bind(cursors);
  const selectAll = cursors.selectAll.bind(cursors);

  function startFromWord(find: FindController): boolean {
    const start = cursors?.getSession(find)
      ? undefined
      : selectedWordStart(editor);

    if (start) {
      editor.setPosition(start);
    }

    return start !== undefined;
  }

  cursors.addSelectionToNextFindMatch = (find) => {
    // From a bare cursor the first step only selects the word again.
    if (startFromWord(find)) {
      addNext(find);
    }

    addNext(find);
  };

  cursors.selectAll = (find) => {
    startFromWord(find);
    selectAll(find);
  };
}
