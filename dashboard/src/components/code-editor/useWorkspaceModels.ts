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
import { getCurrentScope, onScopeDispose, shallowRef, type ShallowRef } from 'vue';
import type { EditorFiles } from '@/composables/useEditorBridge';
import { monacoLanguageOf } from './editor-languages';

export type MonacoApi = Pick<typeof monaco, 'editor' | 'Uri'>;

export type WorkspaceModels = {
  /** The file paths, sorted, as the file list and the tabs show them. */
  paths: Readonly<ShallowRef<readonly string[]>>;
  modelOf: (path: string) => monaco.editor.ITextModel | undefined;
  pathOf: (uri: monaco.Uri) => string | undefined;
  /** The text of every file as it is in the editor now: what Save sends. */
  snapshot: () => EditorFiles;
  create: (path: string) => string | null;
  /** Writes a file with its text: a new one, or over the one at that path. */
  put: (path: string, text: string) => void;
  rename: (from: string, to: string) => string | null;
  remove: (path: string) => boolean;
  dispose: () => void;
};

const TAB_SIZE = 2;

// A file:/// URI per path is what lets the language service resolve `./helper` to a sibling model.
function uriOf(api: MonacoApi, path: string): monaco.Uri {
  return api.Uri.file(`/${path}`);
}

/** A typed path with empty segments and outer spaces dropped (server editor.js normalizePath). */
export function cleanPath(raw: string): string {
  return raw
    .split('/')
    .map((segment) => segment.trim())
    .filter((segment) => segment.length > 0)
    .join('/');
}

/**
 * One Monaco model per project file, disposed with the scope that made them. Files can be added, renamed
 * and deleted; `onEdit` hears every keystroke in any file and every such change.
 */
export function useWorkspaceModels(
  api: MonacoApi,
  files: EditorFiles,
  onEdit: () => void = () => undefined,
) {
  const models = new Map<string, monaco.editor.ITextModel>();
  const paths = shallowRef<readonly string[]>([]);

  function add(path: string, text: string): void {
    const model = api.editor.createModel(text, monacoLanguageOf(path), uriOf(api, path));

    // A text without a line break gets the line ending of the computer, so on Windows a new line became \r\n.
    if (!text.includes('\n')) {
      model.setEOL(api.editor.EndOfLineSequence.LF);
    }

    model.updateOptions({ tabSize: TAB_SIZE, insertSpaces: true });
    model.onDidChangeContent(onEdit);
    models.set(path, model);
  }

  function listChanged(): void {
    paths.value = [...models.keys()].sort();
  }

  for (const [path, text] of Object.entries(files)) {
    add(path, text);
  }

  listChanged();

  /** The new file's path, or null when the cleaned path is empty or taken. */
  function create(raw: string): string | null {
    const path = cleanPath(raw);

    if (path === '' || models.has(path))
      return null;

    add(path, '');
    listChanged();
    onEdit();

    return path;
  }

  // A replaced file keeps its undo steps, so Ctrl+Z brings the old text back.
  function put(path: string, text: string): void {
    const model = models.get(path);

    if (model) {
      model.pushEditOperations([], [{ range: model.getFullModelRange(), text }], () => null);

      return;
    }

    add(path, text);
    listChanged();
    onEdit();
  }

  // A model's URI is fixed, so a rename is a new model with the text and the old one disposed.
  function rename(from: string, raw: string): string | null {
    const path = cleanPath(raw);
    const model = models.get(from);

    if (!model || path === '' || models.has(path))
      return null;

    add(path, model.getValue());
    models.delete(from);
    model.dispose();
    listChanged();
    onEdit();

    return path;
  }

  function remove(path: string): boolean {
    const model = models.get(path);

    if (!model)
      return false;

    models.delete(path);
    model.dispose();
    listChanged();
    onEdit();

    return true;
  }

  function dispose(): void {
    models.forEach((model) => model.dispose());
    models.clear();
    listChanged();
  }

  if (getCurrentScope()) {
    onScopeDispose(dispose);
  }

  return {
    paths,
    modelOf: (path) => models.get(path),
    pathOf: (uri) => [...models].find(([, model]) => model.uri.toString() === uri.toString())?.[0],
    snapshot: () => Object.fromEntries(
      [...models].map(([path, model]) => [path, model.getValue()]),
    ),
    create,
    put,
    rename,
    remove,
    dispose,
  } as const satisfies WorkspaceModels;
}
