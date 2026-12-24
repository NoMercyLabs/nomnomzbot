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
import { useI18n } from 'vue-i18n';

import type { ActionRequiredItem } from '@/api/actionRequired';
import { attentionWords } from '@/api/actionRequiredText';
import { ensureWords, schemaWords } from '@/i18n';

// The words of one attention notice. A notice names an action the way the pipeline editor does,
// so this loads those words; the flag makes a computed list read them again when they arrive.
export function useAttentionWords() {
  const { t, te, locale } = useI18n();
  const wordsReady = ref(false);

  void ensureWords(schemaWords).then(() => {
    wordsReady.value = true;
  });

  return (item: ActionRequiredItem) => {
    void wordsReady.value;

    return attentionWords(item, {
      t,
      te,
      locale,
    });
  };
}
