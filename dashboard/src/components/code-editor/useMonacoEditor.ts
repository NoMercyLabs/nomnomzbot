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

import * as monaco from 'monaco-editor/editor/editor.api.js';
import { onBeforeUnmount, onMounted, shallowRef, watch, type ShallowRef } from 'vue';

// The editor options of the server editor (editor.js createEditor), the text at the dashboard's text-sm size.
const EDITOR_OPTIONS = {
  automaticLayout: true,
  fixedOverflowWidgets: true,
  minimap: {
    enabled: true,
    renderCharacters: false,
    maxColumn: 80,
  },
  // The stack of Tailwind's font-mono, which the problems list uses too; the dashboard has no mono token.
  fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
  fontSize: 14,
  lineHeight: 20,
  scrollBeyondLastLine: false,
  smoothScrolling: true,
  renderLineHighlight: 'all',
  bracketPairColorization: { enabled: true },
  guides: { bracketPairs: true, indentation: true },
  stickyScroll: { enabled: true },
  folding: true,
  linkedEditing: true,
  formatOnPaste: true,
  suggestOnTriggerCharacters: true,
  quickSuggestions: {
    other: true,
    comments: false,
    strings: false,
  },
  parameterHints: { enabled: true },
  inlayHints: { enabled: 'on' },
  occurrencesHighlight: 'singleFile',
  multiCursorModifier: 'ctrlCmd',
  tabSize: 2,
  padding: { top: 8, bottom: 8 },
} as const satisfies monaco.editor.IStandaloneEditorConstructionOptions;

type EditorHost = Readonly<ShallowRef<HTMLElement | null>>;

/** The Monaco editor in `host`, showing `model()`; Ctrl+S runs `onSave`. */
export function useMonacoEditor(
  host: EditorHost,
  model: () => monaco.editor.ITextModel | undefined,
  onSave: () => void,
): ShallowRef<monaco.editor.IStandaloneCodeEditor | undefined> {
  const editor = shallowRef<monaco.editor.IStandaloneCodeEditor>();

  onMounted(() => {
    if (!host.value) return;

    editor.value = monaco.editor.create(host.value, { ...EDITOR_OPTIONS, model: model() ?? null });
    editor.value.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, onSave);
  });

  watch(model, (next) => {
    editor.value?.setModel(next ?? null);
    editor.value?.focus();
  });

  onBeforeUnmount(() => editor.value?.dispose());

  return editor;
}
