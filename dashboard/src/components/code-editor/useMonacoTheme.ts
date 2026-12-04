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

function buildColors(readColor: ReturnType<typeof createColorReader>): Record<string, string> {
  const style = getComputedStyle(document.documentElement);
  const tokenValue = (token: string): string => style.getPropertyValue(token).trim();
  const plain = Object.entries(TOKEN_COLORS)
    .map(([key, token]) => [key, readColor(tokenValue(token))] as const);
  const tints = Object.entries(TINTS)
    .map(([key, tint]) => [key, readColor(tokenValue(tint.token), tint.alpha)] as const);

  return Object.fromEntries(merge(plain, tints));
}

/** Paints Monaco with the dashboard's tokens, and paints it again when the theme or the accent changes. */
export function useMonacoTheme(): void {
  const readColor = createColorReader();

  function apply(): void {
    monaco.editor.defineTheme(THEME_NAME, {
      base: isLight()
        ? 'vs'
        : 'vs-dark',
      inherit: true,
      rules: [],
      colors: buildColors(readColor),
    });

    monaco.editor.setTheme(THEME_NAME);
  }

  // The theme is the `light` class on <html>; the accent is set as inline custom properties on it.
  const observer = new MutationObserver(apply);

  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['class', 'style'] });
  onScopeDispose(() => observer.disconnect());
  apply();
}
