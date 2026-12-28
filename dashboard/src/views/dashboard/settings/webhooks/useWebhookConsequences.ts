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

import { humanize } from '@/lib/text';

import type { WebhookBlastRadius } from '@/api/webhooks';

// What the delete of a webhook breaks, one line per kind of use, from the count the bot made.
export function useWebhookConsequences(): (blast: WebhookBlastRadius) => string[] {
  const { t, te } = useI18n();

  function categoryLabel(key: string): string {
    const path = `dashboard.settings.webhooks.delete.category.${key}`;

    return te(path)
      ? t(path)
      : humanize(key);
  }

  return (blast) => {
    const lines = blast.categories
      .filter((category) => Number(category.count) > 0)
      .map((category) => {
        const what = categoryLabel(category.categoryKey);

        return t('dashboard.settings.webhooks.delete.line', { count: Number(category.count), what });
      });

    if (lines.length === 0)
      return [t('dashboard.settings.webhooks.delete.nothing')];

    if (blast.isMinimum) {
      lines.push(t('dashboard.settings.webhooks.delete.minimum'));
    }

    return lines;
  };
}
