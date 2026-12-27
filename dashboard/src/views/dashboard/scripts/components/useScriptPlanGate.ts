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

import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useScriptPlan } from '@/api/codeScripts';
import { useChannelIdWhen } from '@/composables/useCan';

// Whether the plan of this channel lets it write and run code scripts. Everyone who may write scripts reads
// it, also without the right to see billing. A read that failed does not block: the bot refuses the write
// itself, and its text is shown instead. Every caller shares one read.
export function useScriptPlanGate() {
  const { t } = useI18n();
  const plan = useScriptPlan(useChannelIdWhen('code:script:author'));

  const blocked = computed<boolean>(() => plan.data.value?.includesScripts === false);

  const reason = computed<string | undefined>(() =>
    blocked.value
      ? t('dashboard.scripts.planNotice')
      : undefined);

  return { blocked, reason };
}
