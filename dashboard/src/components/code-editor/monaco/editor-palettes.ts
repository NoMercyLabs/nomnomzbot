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

/**
 * The named syntax themes of the code editor. Each one answers the same tokens the dashboard theme reads from CSS
 * (the editor chrome and the syntax kinds), with the colors its authors publish. "Match the dashboard", light and
 * dark keep reading the live dashboard tokens instead.
 */
// The tokens every palette answers: the editor chrome the theme reads, and one color per syntax kind.
export const PALETTE_TOKENS = [
  '--card',
  '--card-foreground',
  '--muted',
  '--muted-foreground',
  '--foreground',
  '--popover',
  '--popover-foreground',
  '--border',
  '--ring',
  '--primary',
  '--destructive',
  '--warning',
  '--syntax-comment',
  '--syntax-keyword',
  '--syntax-string',
  '--syntax-number',
  '--syntax-type',
  '--syntax-function',
  '--syntax-tag',
  '--syntax-attribute',
] as const;

type PaletteToken = (typeof PALETTE_TOKENS)[number];

export type EditorPalette = {
  light: boolean;
  colors: Record<PaletteToken, string>;
};

export const EDITOR_PALETTES = {
  'high-contrast-dark': {
    light: false,
    colors: {
      '--card': '#000000',
      '--card-foreground': '#ffffff',
      '--muted': '#1a1a1a',
      '--muted-foreground': '#ffffff',
      '--foreground': '#ffffff',
      '--popover': '#0c0c0c',
      '--popover-foreground': '#ffffff',
      '--border': '#6fc3df',
      '--ring': '#f38518',
      '--primary': '#f38518',
      '--destructive': '#f48771',
      '--warning': '#ffd370',
      '--syntax-comment': '#7ca668',
      '--syntax-keyword': '#569cd6',
      '--syntax-string': '#ce9178',
      '--syntax-number': '#b5cea8',
      '--syntax-type': '#4ec9b0',
      '--syntax-function': '#dcdcaa',
      '--syntax-tag': '#569cd6',
      '--syntax-attribute': '#9cdcfe',
    },
  },
  'high-contrast-light': {
    light: true,
    colors: {
      '--card': '#ffffff',
      '--card-foreground': '#000000',
      '--muted': '#f2f2f2',
      '--muted-foreground': '#292929',
      '--foreground': '#000000',
      '--popover': '#ffffff',
      '--popover-foreground': '#000000',
      '--border': '#0f4a85',
      '--ring': '#006bbd',
      '--primary': '#0f4a85',
      '--destructive': '#b5200d',
      '--warning': '#895503',
      '--syntax-comment': '#515151',
      '--syntax-keyword': '#0f4a85',
      '--syntax-string': '#a31515',
      '--syntax-number': '#096d48',
      '--syntax-type': '#185e73',
      '--syntax-function': '#5e2cbc',
      '--syntax-tag': '#0f4a85',
      '--syntax-attribute': '#264f78',
    },
  },
  'one-dark': {
    light: false,
    colors: {
      '--card': '#282c34',
      '--card-foreground': '#abb2bf',
      '--muted': '#2c313c',
      '--muted-foreground': '#636d83',
      '--foreground': '#abb2bf',
      '--popover': '#21252b',
      '--popover-foreground': '#abb2bf',
      '--border': '#181a1f',
      '--ring': '#528bff',
      '--primary': '#528bff',
      '--destructive': '#e06c75',
      '--warning': '#e5c07b',
      '--syntax-comment': '#5c6370',
      '--syntax-keyword': '#c678dd',
      '--syntax-string': '#98c379',
      '--syntax-number': '#d19a66',
      '--syntax-type': '#e5c07b',
      '--syntax-function': '#61afef',
      '--syntax-tag': '#e06c75',
      '--syntax-attribute': '#d19a66',
    },
  },
  'github-light': {
    light: true,
    colors: {
      '--card': '#ffffff',
      '--card-foreground': '#24292f',
      '--muted': '#f6f8fa',
      '--muted-foreground': '#8c959f',
      '--foreground': '#24292f',
      '--popover': '#ffffff',
      '--popover-foreground': '#24292f',
      '--border': '#d0d7de',
      '--ring': '#0969da',
      '--primary': '#0969da',
      '--destructive': '#cf222e',
      '--warning': '#9a6700',
      '--syntax-comment': '#6e7781',
      '--syntax-keyword': '#cf222e',
      '--syntax-string': '#0a3069',
      '--syntax-number': '#0550ae',
      '--syntax-type': '#953800',
      '--syntax-function': '#8250df',
      '--syntax-tag': '#116329',
      '--syntax-attribute': '#0550ae',
    },
  },
  dracula: {
    light: false,
    colors: {
      '--card': '#282a36',
      '--card-foreground': '#f8f8f2',
      '--muted': '#44475a',
      '--muted-foreground': '#6272a4',
      '--foreground': '#f8f8f2',
      '--popover': '#21222c',
      '--popover-foreground': '#f8f8f2',
      '--border': '#191a21',
      '--ring': '#bd93f9',
      '--primary': '#bd93f9',
      '--destructive': '#ff5555',
      '--warning': '#ffb86c',
      '--syntax-comment': '#6272a4',
      '--syntax-keyword': '#ff79c6',
      '--syntax-string': '#f1fa8c',
      '--syntax-number': '#bd93f9',
      '--syntax-type': '#8be9fd',
      '--syntax-function': '#50fa7b',
      '--syntax-tag': '#ff79c6',
      '--syntax-attribute': '#50fa7b',
    },
  },
  monokai: {
    light: false,
    colors: {
      '--card': '#272822',
      '--card-foreground': '#f8f8f2',
      '--muted': '#3e3d32',
      '--muted-foreground': '#90908a',
      '--foreground': '#f8f8f2',
      '--popover': '#1e1f1c',
      '--popover-foreground': '#f8f8f2',
      '--border': '#1e1f1c',
      '--ring': '#75715e',
      '--primary': '#75715e',
      '--destructive': '#f92672',
      '--warning': '#fd971f',
      '--syntax-comment': '#75715e',
      '--syntax-keyword': '#f92672',
      '--syntax-string': '#e6db74',
      '--syntax-number': '#ae81ff',
      '--syntax-type': '#66d9ef',
      '--syntax-function': '#a6e22e',
      '--syntax-tag': '#f92672',
      '--syntax-attribute': '#a6e22e',
    },
  },
} as const satisfies Record<string, EditorPalette>;

export type EditorPaletteName = keyof typeof EDITOR_PALETTES;

export const EDITOR_PALETTE_NAMES = Object.keys(EDITOR_PALETTES) as EditorPaletteName[];

export function isPaletteName(value: string): value is EditorPaletteName {
  return Object.hasOwn(EDITOR_PALETTES, value);
}
