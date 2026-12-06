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

// One editor shows one file at a time; switching tabs swaps its model, and Monaco starts each model with a fresh
// view. Each file's view (folds, cursor, selection, scroll) is kept by its address and put back when it returns,
// as VS Code does (owner 2026-12-06: "a collapsed tree in the editor should stay collapsed when switching tabs").
export type ViewStateEditor<Model extends { uri: { toString: () => string } }, State> = {
  getModel: () => Model | null;
  saveViewState: () => State | null;
  setModel: (model: Model | null) => void;
  restoreViewState: (state: State) => void;
};

export function useViewStates<Model extends { uri: { toString: () => string } }, State>() {
  const saved = new Map<string, State>();

  function swap(editor: ViewStateEditor<Model, State>, next: Model | null): void {
    const current = editor.getModel();
    const state = editor.saveViewState();

    if (current !== null && state !== null) {
      saved.set(current.uri.toString(), state);
    }

    editor.setModel(next);

    const back = next === null
      ? undefined
      : saved.get(next.uri.toString());

    if (back !== undefined) {
      editor.restoreViewState(back);
    }
  }

  return { swap };
}
