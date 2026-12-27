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

import { useMediaQuery } from '@vueuse/core';
import { watch } from 'vue';

import { showLessMotion } from '@/lib/motion';

// Less motion on the page when the device asks for it, or when the person chose it here (useReadability.ts). It
// follows a change of either one at once. The public site has no choice of its own and follows the device only.
export function useLessMotion(chosen: () => boolean = () => false): void {
  const deviceAsks = useMediaQuery('(prefers-reduced-motion: reduce)');

  watch(() => chosen() || deviceAsks.value, showLessMotion, { immediate: true, flush: 'sync' });
}
