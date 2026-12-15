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

import { ref, type Ref } from 'vue';
import type { EditorFiles } from '@/composables/useEditorBridge';

export type UnsavedChanges = {
  /** True when `files` differ from the last saved files: a changed, added or removed file. */
  hasEdits: (files: EditorFiles) => boolean;
  /** The paths of `files` that are new or differ from the last saved files. */
  dirtyPaths: (files: EditorFiles) => string[];
  /** Counts the accepted saves, so a reader of `dirtyPaths` can follow a save. */
  saves: Readonly<Ref<number>>;
  /** Makes `files` the saved baseline; only a compile the host accepted calls it. */
  accept: (files: EditorFiles) => void;
};

function sameFiles(a: EditorFiles, b: EditorFiles): boolean {
  const paths = Object.keys(a);

  return paths.length === Object.keys(b).length && paths.every((path) => a[path] === b[path]);
}

/** The saved baseline of a project, starting at the files it opened with (server editor.js hasUnsavedEdits). */
export function useUnsavedChanges(opened: EditorFiles) {
  let saved = { ...opened };
  const saves = ref<number>(0);

  return {
    hasEdits: (files) => !sameFiles(saved, files),
    dirtyPaths: (files) => Object.keys(files).filter((path) => saved[path] !== files[path]),
    saves,
    accept: (files) => {
      saved = { ...files };
      saves.value++;
    },
  } as const satisfies UnsavedChanges;
}
