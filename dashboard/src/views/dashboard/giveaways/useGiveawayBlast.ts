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

import type { GiveawayBlastRadius } from '@/api/giveaways';
import { humanize } from '@/lib/text';

// What a delete of a giveaway or a code pool also removes, one line per kind, for the confirm.
export function useGiveawayBlast() {
  const { t, te } = useI18n();

  function categoryLabel(key: string): string {
    return te(key)
      ? t(key)
      : humanize(key.split('.').pop() ?? key).toLowerCase();
  }

  return (blast: GiveawayBlastRadius): string[] => {
    const key = blast.isMinimum
      ? 'dashboard.giveaways.delete.lineAtLeast'
      : 'dashboard.giveaways.delete.line';
    const lines = blast.categories
      .filter((category) => Number(category.count) > 0)
      .map((category) => {
        const what = categoryLabel(category.categoryKey);

        return t(key, { count: Number(category.count), what });
      });

    return lines.length > 0
      ? lines
      : [t('dashboard.giveaways.delete.nothing')];
  };
}
