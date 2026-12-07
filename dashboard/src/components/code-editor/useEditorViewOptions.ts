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
import type * as monaco from 'monaco-editor/editor/editor.api.js';
import { watch, type ShallowRef } from 'vue';
import type { EditorPaletteName } from './monaco/editor-palettes';

// The keys and the on/off text of the server editor (editor.js WRAP_STORAGE_KEY, MINIMAP_STORAGE_KEY), so a choice
// made in the old editor holds here too.
export const WRAP_STORAGE_KEY = 'nnz.editor.wrap';
export const MINIMAP_STORAGE_KEY = 'nnz.editor.minimap';

export type EditorThemeMode = 'match' | 'light' | 'dark' | EditorPaletteName;
export type EditorIndent = 'spaces' | 'tabs';
export type EditorWhitespace = 'none' | 'boundary' | 'all';

// The font sizes the picker offers; the line height keeps the 14 px : 20 px ratio the editor always had.
export const FONT_SIZES = [12, 13, 14, 15, 16, 17, 18, 19, 20] as const;
export const TAB_SIZES = [2, 4] as const;

const BASE_FONT_SIZE = 14;
const BASE_LINE_HEIGHT = 20;

const DEFAULTS = {
  theme: 'match',
  fontSize: BASE_FONT_SIZE,
  tabSize: 2,
  indent: 'spaces',
  wrap: false,
  minimap: true,
  lineNumbers: true,
  whitespace: 'none',
  stickyScroll: true,
  bracketColors: true,
  ligatures: false,
  vim: false,
  strictRules: true,
} as const satisfies Record<string, boolean | number | string>;

const onOff = {
  read: (raw: string) => raw === 'on',
  write: (on: boolean) =>
    on
      ? 'on'
      : 'off',
} as const;

function lineHeightOf(fontSize: number): number {
  return Math.round(fontSize * BASE_LINE_HEIGHT / BASE_FONT_SIZE);
}

/**
 * The viewer's own editor settings: each one is kept for the next open of the editor (owner 2026-10-07, and
 * 2026-12-05 for the settings dialog). Word wrap and the minimap keep the storage text of the server editor.
 */
export function useEditorSettings() {
  const theme = useStorage<EditorThemeMode>('nnz.editor.theme', DEFAULTS.theme);
  const fontSize = useStorage<number>('nnz.editor.fontSize', DEFAULTS.fontSize);
  const tabSize = useStorage<number>('nnz.editor.tabSize', DEFAULTS.tabSize);
  const indent = useStorage<EditorIndent>('nnz.editor.indent', DEFAULTS.indent);
  const wrap = useStorage<boolean>(WRAP_STORAGE_KEY, DEFAULTS.wrap, undefined, {
    serializer: onOff,
  });
  const minimap = useStorage<boolean>(MINIMAP_STORAGE_KEY, DEFAULTS.minimap, undefined, {
    serializer: onOff,
  });
  const lineNumbers = useStorage<boolean>('nnz.editor.lineNumbers', DEFAULTS.lineNumbers);
  const whitespace = useStorage<EditorWhitespace>('nnz.editor.whitespace', DEFAULTS.whitespace);
  const stickyScroll = useStorage<boolean>('nnz.editor.stickyScroll', DEFAULTS.stickyScroll);
  const bracketColors = useStorage<boolean>('nnz.editor.bracketColors', DEFAULTS.bracketColors);
  const ligatures = useStorage<boolean>('nnz.editor.ligatures', DEFAULTS.ligatures);
  const vim = useStorage<boolean>('nnz.editor.vim', DEFAULTS.vim);
  const strictRules = useStorage<boolean>('nnz.editor.strictRules', DEFAULTS.strictRules);

  function reset(): void {
    theme.value = DEFAULTS.theme;
    fontSize.value = DEFAULTS.fontSize;
    tabSize.value = DEFAULTS.tabSize;
    indent.value = DEFAULTS.indent;
    wrap.value = DEFAULTS.wrap;
    minimap.value = DEFAULTS.minimap;
    lineNumbers.value = DEFAULTS.lineNumbers;
    whitespace.value = DEFAULTS.whitespace;
    stickyScroll.value = DEFAULTS.stickyScroll;
    bracketColors.value = DEFAULTS.bracketColors;
    ligatures.value = DEFAULTS.ligatures;
    vim.value = DEFAULTS.vim;
    strictRules.value = DEFAULTS.strictRules;
  }

  return {
    theme,
    fontSize,
    tabSize,
    indent,
    wrap,
    minimap,
    lineNumbers,
    whitespace,
    stickyScroll,
    bracketColors,
    ligatures,
    vim,
    strictRules,
    reset,
  } as const;
}

export type EditorSettings = ReturnType<typeof useEditorSettings>;

// The settings as the editor takes them. Detecting the indent of a file is off, so the viewer's choice holds.
function toEditorOptions(
  settings: EditorSettings,
): monaco.editor.IEditorOptions & monaco.editor.IGlobalEditorOptions {
  return {
    fontSize: settings.fontSize.value,
    lineHeight: lineHeightOf(settings.fontSize.value),
    tabSize: settings.tabSize.value,
    insertSpaces: settings.indent.value === 'spaces',
    detectIndentation: false,
    wordWrap: settings.wrap.value
      ? 'on'
      : 'off',
    minimap: {
      enabled: settings.minimap.value,
      renderCharacters: false,
      maxColumn: 80,
    },
    lineNumbers: settings.lineNumbers.value
      ? 'on'
      : 'off',
    renderWhitespace: settings.whitespace.value,
    stickyScroll: { enabled: settings.stickyScroll.value },
    bracketPairColorization: { enabled: settings.bracketColors.value },
    fontLigatures: settings.ligatures.value,
  };
}

/** Every setting reaches the editor at once. */
export function useEditorViewOptions(
  editor: Readonly<ShallowRef<monaco.editor.IStandaloneCodeEditor | undefined>>,
  settings: EditorSettings,
): void {
  watch(() => [editor.value, toEditorOptions(settings)] as const, ([instance, options]) => {
    instance?.updateOptions(options);
  }, { immediate: true });

  watch([editor, settings.wrap], ([instance, on]) => {
    if (on) {
      instance?.setScrollLeft(0);
    }
  });
}
