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
import { onScopeDispose } from 'vue';
import { merge } from '@/lib/array';
import { loadSyntaxHighlighting } from './monaco/syntax-highlighting';
import { SYNTAX_KINDS } from './monaco/syntax-scopes';

const THEME_NAME = 'nnz-dashboard';

// Monaco color key -> the dashboard token it is painted with. A selection and a line highlight are tints.
const TOKEN_COLORS = {
  'editor.background': '--card',
  'editor.foreground': '--card-foreground',
  'editorGutter.background': '--card',
  'editorLineNumber.foreground': '--muted-foreground',
  'editorLineNumber.activeForeground': '--foreground',
  'editorCursor.foreground': '--foreground',
  'editor.lineHighlightBorder': '--muted',
  'editorError.foreground': '--destructive',
  'editorWarning.foreground': '--warning',
  'editorWidget.background': '--popover',
  'editorWidget.foreground': '--popover-foreground',
  'editorWidget.border': '--border',
  'editorHoverWidget.background': '--popover',
  'editorHoverWidget.border': '--border',
  'editorSuggestWidget.background': '--popover',
  'editorSuggestWidget.foreground': '--popover-foreground',
  'editorSuggestWidget.border': '--border',
  'editorSuggestWidget.selectedBackground': '--muted',
  focusBorder: '--ring',
} as const satisfies Record<string, `--${string}`>;

const TINTS = {
  'editor.selectionBackground': { token: '--primary', alpha: 0.32 },
  'editor.inactiveSelectionBackground': { token: '--primary', alpha: 0.16 },
  'editor.lineHighlightBackground': { token: '--muted', alpha: 0.6 },
} as const satisfies Record<string, { token: `--${string}`; alpha: number }>;

const BYTE_HEX = 16;

function toHexByte(value: number): string {
  return value.toString(BYTE_HEX).padStart(2, '0');
}

// Monaco takes only #rrggbb(aa); the tokens are oklch. A one-pixel canvas resolves any CSS color.
function createColorReader(): (cssColor: string, alpha?: number) => string {
  const context = document.createElement('canvas').getContext('2d', { willReadFrequently: true });

  return (cssColor, alpha = 1) => {
    if (!context)
      return '';

    context.clearRect(0, 0, 1, 1);
    context.fillStyle = cssColor;
    context.fillRect(0, 0, 1, 1);
    const [red = 0, green = 0, blue = 0] = context.getImageData(0, 0, 1, 1).data;

    return `#${[red, green, blue, Math.round(alpha * 255)].map(toHexByte).join('')}`;
  };
}

function isLight(): boolean {
  return document.documentElement.classList.contains('light');
}

type ColorReader = ReturnType<typeof createColorReader>;

function tokenReader(): (token: string) => string {
  const style = getComputedStyle(document.documentElement);

  return (token) => style.getPropertyValue(token).trim();
}

// Each syntax kind's first scope is the token name the Shiki tokenizer gives it (syntax-highlighting.ts).
function buildRules(readColor: ColorReader): monaco.editor.ITokenThemeRule[] {
  const tokenValue = tokenReader();

  return SYNTAX_KINDS.map((kind) => ({
    token: kind.scopes[0],
    foreground: readColor(tokenValue(kind.token)),
  }));
}

function buildColors(readColor: ColorReader): Record<string, string> {
  const tokenValue = tokenReader();
  const plain = Object.entries(TOKEN_COLORS)
    .map(([key, token]) => [key, readColor(tokenValue(token))] as const);
  const tints = Object.entries(TINTS)
    .map(([key, tint]) => [key, readColor(tokenValue(tint.token), tint.alpha)] as const);

  return Object.fromEntries(merge(plain, tints));
}

/**
 * Paints Monaco and its code with the dashboard's tokens, and paints it again when the theme or the accent
 * changes. Call it before the models are made: it registers the languages they need.
 */
export function useMonacoTheme(): void {
  const readColor = createColorReader();

  function apply(): void {
    monaco.editor.defineTheme(THEME_NAME, {
      base: isLight()
        ? 'vs'
        : 'vs-dark',
      inherit: true,
      rules: buildRules(readColor),
      colors: buildColors(readColor),
    });

    monaco.editor.setTheme(THEME_NAME);
  }

  // The theme is the `light` class on <html>; the accent is set as inline custom properties on it.
  const observer = new MutationObserver(apply);
  let active = true;

  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['class', 'style'] });

  onScopeDispose(() => {
    active = false;
    observer.disconnect();
  });

  apply();

  // Shiki defines its own theme under this name when its grammars are in, so the dashboard's goes on again.
  void loadSyntaxHighlighting(THEME_NAME).then(() => {
    if (active) {
      apply();
    }
  });
}
