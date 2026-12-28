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

import { ensureWords } from '@/i18n';
import { humanize } from '@/lib/text';
import { limitWords } from '@/views/dashboard/settings/resource-limits/limitedResources';
import { unitOf } from '@/views/dashboard/settings/resource-limits/limitUnits';

// The name of a limit with the unit its number is typed in: "Sound clip storage (bytes)". A key the dashboard
// has no name for shows in readable words.
export function useLimitName() {
  const { t, te } = useI18n();

  void ensureWords(limitWords);

  function limitName(limitKey: string): string {
    const words = `dashboard.settings.resourceLimits.limits.names.${limitKey}`;
    const name = te(words)
      ? t(words)
      : humanize(limitKey);

    switch (unitOf(limitKey)) {
      case 'bytes':
        return t('dashboard.admin.billing.tiers.inBytes', { name });
      case 'milliseconds':
        return t('dashboard.admin.billing.tiers.inMilliseconds', { name });
      case 'count':
        return name;
    }
  }

  return { limitName } as const;
}
