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

import { lessMotion } from '@/lib/motion';

import { useViewStates } from './editor-view-states';
import { followVueBlock } from './monaco/language-rules';
import { keepToWholeWords } from './monaco/whole-word-cursors';

// The editor options of the server editor (editor.js createEditor), the text at the dashboard's text-sm size.
const EDITOR_OPTIONS = {
  automaticLayout: true,
  fixedOverflowWidgets: true,
  minimap: {
    enabled: true,
    renderCharacters: false,
    maxColumn: 80,
  },
  fontSize: 14,
  lineHeight: 20,
  scrollBeyondLastLine: false,
  renderLineHighlight: 'all',
  bracketPairColorization: { enabled: true },
  guides: { bracketPairs: true, indentation: true },
  stickyScroll: { enabled: true },
  folding: true,
  linkedEditing: true,
  suggestOnTriggerCharacters: true,
  // Only what the language services know; the loose words of the file are noise.
  wordBasedSuggestions: 'off',
  quickSuggestions: {
    other: true,
    comments: false,
    strings: false,
  },
  parameterHints: { enabled: true },
  inlayHints: { enabled: 'on' },
  occurrencesHighlight: 'singleFile',
  multiCursorModifier: 'ctrlCmd',
  // `interval` and `Interval` are two names.
  selectedTextMatchMode: 'caseSensitive',
  tabSize: 2,
  padding: { top: 8, bottom: 8 },
} as const satisfies monaco.editor.IStandaloneEditorConstructionOptions;

type EditorHost = Readonly<ShallowRef<HTMLElement | null>>;

// The dashboard's code font token (tokens.css --font-code), the one font-mono uses too. Monaco takes the names
// themselves: its canvases cannot read a var().
function codeFont(): string {
  return getComputedStyle(document.documentElement).getPropertyValue('--font-code').trim() || 'monospace';
}

/** The Monaco editor in `host`, showing `model()`; Ctrl+S runs `onSave`. */
export function useMonacoEditor(
  host: EditorHost,
  model: () => monaco.editor.ITextModel | undefined,
  onSave: () => void,
): ShallowRef<monaco.editor.IStandaloneCodeEditor | undefined> {
  const editor = shallowRef<monaco.editor.IStandaloneCodeEditor>();

  let unmounted = false;
  let vueRules: monaco.IDisposable | undefined;

  onMounted(async () => {
    const fontFamily = codeFont();

    // Monaco measures the glyph widths once and never again when a web font arrives later, so the face must be
    // in first; otherwise the cursor drifts off the letters (Consolas is narrower than JetBrains Mono).
    await document.fonts.load(`${EDITOR_OPTIONS.fontSize}px ${fontFamily}`);

    if (unmounted || !host.value) return;

    editor.value = monaco.editor.create(host.value, {
      ...EDITOR_OPTIONS,
      smoothScrolling: !lessMotion(),
      fontFamily,
      model: model() ?? null,
    });

    editor.value.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, onSave);
    keepToWholeWords(editor.value);
    vueRules = followVueBlock(editor.value);
  });

  const views = useViewStates<monaco.editor.ITextModel, monaco.editor.ICodeEditorViewState>();

  watch(model, (next) => {
    if (!editor.value) return;

    views.swap(editor.value, next ?? null);
    editor.value.focus();
  });

  onBeforeUnmount(() => {
    unmounted = true;
    vueRules?.dispose();
    editor.value?.dispose();
  });

  return editor;
}
