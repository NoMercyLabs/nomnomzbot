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

import { computed, ref, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { ensureWords, schemaWords } from '@/i18n';

import { actionGroups } from './stepGroups';
import { pipelineWords } from './stepWords';

// The catalog's steps in groups, for a page outside the pipelines pages. The bot names a category with a schema
// label key; a page that never loaded those words would show the raw key, so this brings them itself, with the
// words a search finds a step by. A caller that lists no steps passes wanted = false and loads nothing.
export function useStepGroups(actions: Ref<PipelineActionDescriptor[]>, wanted = true) {
  const { t, te } = useI18n();
  const text = useLocalizedText();
  const wordsReady = ref(!wanted);

  if (wanted) {
    void Promise.all([ensureWords(schemaWords), ensureWords(pipelineWords)]).then(() => {
      wordsReady.value = true;
    });
  }

  const groups = computed(() =>
    wordsReady.value
      ? actionGroups(actions.value, {
          t,
          te,
          text,
        })
      : []);

  return { groups, wordsReady } as const;
}
