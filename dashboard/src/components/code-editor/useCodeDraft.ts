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

// Unsaved code survives a reload, a crash and a closed tab (Stoney, 2026-12-08: "You're supposed to keep changes in
// local state"). The same browser draft as the pipeline editor, fed by the editor's files.
import { ref, shallowRef } from 'vue';
import { useDraftStorage } from '@/composables/useDraftStorage';
import type { EditorFiles } from '@/composables/useEditorBridge';
import type { UnsavedChanges } from './useUnsavedChanges';

export type CodeDraftOptions = {
  /** Names the project in this browser; without one nothing is kept. */
  key: string | undefined;
  opened: EditorFiles;
  current: () => EditorFiles;
  unsaved: UnsavedChanges;
};

export function useCodeDraft(options: CodeDraftOptions) {
  const key = ref<string | null>(options.key
    ? `code.${options.key}`
    : null);
  const files = shallowRef<EditorFiles>(options.opened);
  const dirty = ref<boolean>(false);
  // The saved files themselves are the version: a save made elsewhere since then makes the draft stale.
  const version = ref<string>(JSON.stringify(options.opened));
  const draft = useDraftStorage<EditorFiles>(key, files, dirty, version);

  /** Call after every edit. */
  function follow(): void {
    files.value = options.current();
    dirty.value = options.unsaved.hasEdits(files.value);
  }

  /** Call when the host accepted a save of these files. */
  function saved(accepted: EditorFiles): void {
    version.value = JSON.stringify(accepted);
    follow();
  }

  /** The edits are thrown away: the draft goes, and closing the editor does not write it again. */
  function drop(): void {
    draft.discard();
    key.value = null;
  }

  return {
    stored: draft.stored,
    stale: draft.stale,
    restore: draft.restore,
    discard: draft.discard,
    follow,
    saved,
    drop,
  } as const;
}
