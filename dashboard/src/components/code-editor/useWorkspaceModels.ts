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
import { getCurrentScope, onScopeDispose } from 'vue';
import type { EditorFiles } from '@/composables/useEditorBridge';
import { monacoLanguageOf } from './editor-languages';

export type MonacoApi = Pick<typeof monaco, 'editor' | 'Uri'>;

export type WorkspaceModels = {
  /** The file paths, sorted, as the file list and the tabs show them. */
  paths: readonly string[];
  modelOf: (path: string) => monaco.editor.ITextModel | undefined;
  pathOf: (uri: monaco.Uri) => string | undefined;
  /** The text of every file as it is in the editor now: what Save sends. */
  snapshot: () => EditorFiles;
  dispose: () => void;
};

const TAB_SIZE = 2;

// A file:/// URI per path is what lets the language service resolve `./helper` to a sibling model.
function uriOf(api: MonacoApi, path: string): monaco.Uri {
  return api.Uri.file(`/${path}`);
}

/** One Monaco model per project file, disposed with the scope that made them. */
export function useWorkspaceModels(api: MonacoApi, files: EditorFiles) {
  const models = new Map<string, monaco.editor.ITextModel>();

  for (const [path, text] of Object.entries(files)) {
    const model = api.editor.createModel(text, monacoLanguageOf(path), uriOf(api, path));

    model.updateOptions({ tabSize: TAB_SIZE, insertSpaces: true });
    models.set(path, model);
  }

  const byUri = new Map([...models].map(([path, model]) => [model.uri.toString(), path]));

  function dispose(): void {
    models.forEach((model) => model.dispose());
    models.clear();
    byUri.clear();
  }

  if (getCurrentScope()) {
    onScopeDispose(dispose);
  }

  return {
    paths: [...models.keys()].sort(),
    modelOf: (path) => models.get(path),
    pathOf: (uri) => byUri.get(uri.toString()),
    snapshot: () => Object.fromEntries(
      [...models].map(([path, model]) => [path, model.getValue()]),
    ),
    dispose,
  } as const satisfies WorkspaceModels;
}
