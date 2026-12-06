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

// Owner 2026-12-06: "a collapsed tree in the editor should stay collapsed when switching tabs and comming back".
// A file keeps its folds, cursor and scroll when another tab opens and it comes back, as in VS Code.
import { describe, expect, it } from 'vitest';

import { useViewStates, type ViewStateEditor } from '../editor-view-states';

type Model = { uri: { toString: () => string } };
type State = { folded: string[] };

function modelOf(path: string) {
  return { uri: { toString: () => path } } as const satisfies Model;
}

// An editor that holds one model and one view state at a time, as Monaco does: setModel starts the new model
// with a fresh view state, so a fold is lost unless it is saved and restored.
function fakeEditor() {
  let model: Model | null = null;
  let state: State = { folded: [] };

  const editor = {
    getModel: () => model,
    saveViewState: () => ({ folded: [...state.folded] }),
    setModel: (next) => {
      model = next;
      state = { folded: [] };
    },
    restoreViewState: (saved) => {
      state = saved;
    },
  } as const satisfies ViewStateEditor<Model, State>;

  return {
    editor,
    fold: (name: string) => state.folded.push(name),
    folded: () => state.folded,
  };
}

describe('the view state of each open file', () => {
  it('keeps a fold when another file opens and the first comes back', () => {
    const { editor, fold, folded } = fakeEditor();
    const states = useViewStates<Model, State>();
    const main = modelOf('main.ts');
    const util = modelOf('util.ts');

    states.swap(editor, main);
    fold('SPEECHES');
    states.swap(editor, util);

    expect(folded()).toEqual([]);

    states.swap(editor, main);

    expect(folded()).toEqual(['SPEECHES']);
  });

  it('opens a file never seen before with a fresh view', () => {
    const { editor, fold, folded } = fakeEditor();
    const states = useViewStates<Model, State>();

    states.swap(editor, modelOf('main.ts'));
    fold('SPEECHES');
    states.swap(editor, modelOf('new.ts'));

    expect(folded()).toEqual([]);
  });
});
