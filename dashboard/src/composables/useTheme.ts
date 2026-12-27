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

import { useLocalStorage, useMediaQuery } from '@vueuse/core';
import { computed, watch } from 'vue';

import { repaintAccent } from '@/lib/accent';
import { showTheme, type Theme } from '@/lib/theme';

export type ThemeChoice = Theme | 'device';

export const defaultThemeChoice: ThemeChoice = 'dark';

// Not one of the reading options (useReadability.ts): a preset there sets them all, and it must not change the theme.
// public/first-paint.js reads the same key before the app loads.
export const themeChoice = useLocalStorage<ThemeChoice>('nnz.theme', defaultThemeChoice);

// Keeps the page in the chosen theme: at once on a new choice, also one made in another window, and when the device
// changes between light and dark. main.ts starts it once; the settings page only sets the choice.
export function useTheme(): void {
  const deviceIsLight = useMediaQuery('(prefers-color-scheme: light)');

  const isLight = computed(() =>
    themeChoice.value === 'light' || (themeChoice.value === 'device' && deviceIsLight.value));

  watch(isLight, (light) => {
    showTheme(light
      ? 'light'
      : 'dark');

    repaintAccent();
  }, { immediate: true, flush: 'sync' });
}
