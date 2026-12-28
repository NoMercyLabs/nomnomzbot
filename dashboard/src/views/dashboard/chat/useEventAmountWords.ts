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

import { formatLength } from '@/lib/time';

import type { EventAmount } from './chatEvents';

// An event's amount in the words of the chat: "120 viewers", "1000 Bits", "Tier 1", "2 min".
export function useEventAmountWords(): (amount: EventAmount) => string {
  const { t, locale } = useI18n();

  return (amount) => {
    if (amount.key === 'seconds')
      return formatLength(Number(amount.value), locale.value);

    if (amount.key === 'tier')
      return t('dashboard.chat.event.amount.tier', { tier: amount.value });

    // A price is already written by the platform.
    if (amount.key === 'price')
      return String(amount.value);

    const words = amount.key === 'bits' || amount.key === 'kicks'
      ? 'cheer.amount'
      : 'dashboard.chat.event.amount';

    return t(`${words}.${amount.key}`, { count: Number(amount.value) });
  };
}
