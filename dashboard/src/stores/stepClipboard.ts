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

import type { PipelineStep } from '@/api/pipelines';

// The copied step with its inner steps. It lives for the page session only, so a copy made in one pipeline
// can be pasted into another.
const copied = ref<PipelineStep[]>([]);

export function useStepClipboard() {
  return {
    copied,
    set(steps: PipelineStep[]) {
      copied.value = steps;
    },
    clear() {
      copied.value = [];
    },
  };
}
