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

import { ref } from 'vue';

export type Theme = 'dark' | 'light';

// The bars of a phone's browser around the page. index.html starts with the dark one.
const barColors = { dark: '#121212', light: '#ffffff' } as const satisfies Record<Theme, string>;

const root = document.documentElement;

// The theme on the page now. public/first-paint.js has put its class on <html> before this file loads.
export const shownTheme = ref<Theme>(root.classList.contains('light')
  ? 'light'
  : 'dark');

// public/first-paint.js does the same to the page before the first paint; useTheme.spec.ts keeps the two in step.
export function showTheme(theme: Theme): void {
  root.classList.toggle('light', theme === 'light');
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', barColors[theme]);
  shownTheme.value = theme;
}
