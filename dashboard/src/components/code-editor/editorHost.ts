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

// A page that shows the code editor as its own content (the visual editor's code mode) provides this. The editor
// then has no frame, header or Close of its own: its save controls land in the page's bar, and the page asks the
// editor before it leaves, so unsaved code is never lost.
import type { InjectionKey, Ref, ShallowRef } from 'vue';

// Runs `proceed` at once when nothing is unsaved; otherwise asks first and runs it only when the edits are discarded.
export type CloseGuard = (proceed: () => void) => void;

export type EditorHost = {
  // Where the compile result and Save & Compile go; null until the page has drawn it.
  controls: Readonly<Ref<HTMLElement | null>>;
  // Set by the editor while it is open.
  guard: ShallowRef<CloseGuard | null>;
};

export const editorHostKey: InjectionKey<EditorHost> = Symbol('editorHost');
