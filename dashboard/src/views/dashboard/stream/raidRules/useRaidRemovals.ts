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

import { useI18n } from 'vue-i18n';

import type { RaidRules } from '@/api/schedule';
import { toastWithUndo } from '@/composables/useActionToast';

type KeywordRule = RaidRules['keywords'][number];

// Removing a raid rule or a word offers Undo. A save replaces the whole form with a new copy, so Undo looks the
// place up in the form of that moment and never in the copy the thing was taken from.
export function useRaidRemovals(rules: () => RaidRules | null) {
  const { t } = useI18n();

  function removeRule<Rule>(listOf: (from: RaidRules) => Rule[], index: number): void {
    const before = rules();

    if (before === null) return;

    const removed = listOf(before).splice(index, 1);

    toastWithUndo(t('dashboard.stream.raids.ruleRemoved'), () => {
      const after = rules();

      if (after === null) return;

      listOf(after).splice(index, 0, ...removed);
    });
  }

  // The rule itself while it is in the form. After a save it is the copy with the same reason and words. A rule
  // that was removed too keeps its word for its own Undo.
  function placeOf(rule: KeywordRule): KeywordRule {
    const keywords = rules()?.keywords ?? [];

    if (keywords.includes(rule))
      return rule;

    const words = JSON.stringify(rule.words);

    return keywords.find((saved) =>
      saved.label === rule.label && JSON.stringify(saved.words) === words) ?? rule;
  }

  function offerWordBack(rule: KeywordRule, word: string, index: number): void {
    toastWithUndo(t('dashboard.stream.raids.wordRemoved', { word }), () => {
      const { words } = placeOf(rule);

      // Someone can have typed the word again by hand.
      if (words.some((held) => held.toLowerCase() === word.toLowerCase())) return;

      words.splice(index, 0, word);
    });
  }

  return { removeRule, offerWordBack };
}
