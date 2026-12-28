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

// The words for the signs the server sends as one comma list (ContentSignal and FollowBotIndicator names).
// A sign this client has no words for yet shows the name as the server sent it.
export function useSignNames(): (signs: string) => string {
  const { t, te } = useI18n();

  function nameOf(sign: string): string {
    const key = `dashboard.settings.spamCatches.signs.${sign}`;

    return te(key)
      ? t(key)
      : humanize(sign);
  }

  return (signs: string): string => signs.split(',').filter(Boolean).map(nameOf).join(', ');
}
