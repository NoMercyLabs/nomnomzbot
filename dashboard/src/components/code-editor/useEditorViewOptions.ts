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

import { useStorage } from '@vueuse/core';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { watch, type ShallowRef } from 'vue';

// The keys and the on/off text of the server editor (editor.js WRAP_STORAGE_KEY, MINIMAP_STORAGE_KEY), so a choice
// made in the old editor holds here too.
export const WRAP_STORAGE_KEY = 'nnz.editor.wrap';
export const MINIMAP_STORAGE_KEY = 'nnz.editor.minimap';

const onOff = {
  read: (raw: string) => raw === 'on',
  write: (on: boolean) =>
    on
      ? 'on'
      : 'off',
} as const;

/**
 * Word wrap and the minimap are the viewer's own choice, and the next open of the editor keeps it (owner
 * 2026-10-07). Each change reaches the editor at once.
 */
export function useEditorViewOptions(
  editor: Readonly<ShallowRef<monaco.editor.IStandaloneCodeEditor | undefined>>,
) {
  const wrap = useStorage<boolean>(WRAP_STORAGE_KEY, false, undefined, { serializer: onOff });
  const minimap = useStorage<boolean>(MINIMAP_STORAGE_KEY, true, undefined, { serializer: onOff });

  watch([editor, wrap], ([instance, on]) => {
    instance?.updateOptions({
      wordWrap: on
        ? 'on'
        : 'off',
    });

    if (on) {
      instance?.setScrollLeft(0);
    }
  }, { immediate: true });

  watch([editor, minimap], ([instance, on]) => {
    instance?.updateOptions({
      minimap: {
        enabled: on,
        renderCharacters: false,
        maxColumn: 80,
      },
    });
  }, { immediate: true });

  return {
    wrap,
    minimap,
  } as const;
}
