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

import type { components } from '@/api/schema';

import { useTime } from './useTime';

export type PaidPlanEnd = components['schemas']['PaidPlanEnd'];

// Where a person reads it: before the delete, on the row of the deleted channel, or after a restore.
type PaidPlanMoment = 'deleting' | 'deleted' | 'restored';

// What happens to the paid plan of a deleted channel, in words. Not every plan has a known last day, and not
// every sentence names it: the words with the day live next to the words without, as `<state>On`.
export function usePaidPlanText(): (moment: PaidPlanMoment, plan: PaidPlanEnd) => string {
  const { t, te } = useI18n();
  const time = useTime();

  return (moment, plan) => {
    const words = `frame.channel.paidPlan.${moment}.${plan.state}`;
    const wordsWithDay = `${words}On`;
    const isDayNamed = Boolean(plan.endsAt) && te(wordsWithDay);

    return isDayNamed
      ? t(wordsWithDay, { name: plan.name, when: time.date(plan.endsAt) })
      : t(words, { name: plan.name });
  };
}
