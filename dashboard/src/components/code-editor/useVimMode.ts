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
import type { VimAdapterInstance } from 'monaco-vim';
import { onScopeDispose, watch, type Ref, type ShallowRef } from 'vue';

// Vim motions on the live editor while the setting is on, with the mode line in `status`. The library loads only
// once someone turns vim on, so the editor never pays for it otherwise.
export function useVimMode(
  editor: Readonly<ShallowRef<monaco.editor.IStandaloneCodeEditor | undefined>>,
  enabled: Readonly<Ref<boolean>>,
  status: Readonly<ShallowRef<HTMLElement | null>>,
): void {
  let session: VimAdapterInstance | undefined;
  // Each change starts a new attempt; a load that finishes after a newer change is dropped.
  let attempt = 0;

  function stop(): void {
    session?.dispose();
    session = undefined;
  }

  async function start(
    target: monaco.editor.IStandaloneCodeEditor,
    node: HTMLElement,
    mine: number,
  ): Promise<void> {
    const { initVimMode } = await import('monaco-vim');

    if (mine !== attempt) return;

    session = initVimMode(target, node);
  }

  watch(
    () => [editor.value, enabled.value, status.value] as const,
    ([target, on, node]) => {
      attempt += 1;
      stop();

      if (target && on && node) {
        void start(target, node, attempt);
      }
    },
    { immediate: true },
  );

  onScopeDispose(() => {
    attempt += 1;
    stop();
  });
}
