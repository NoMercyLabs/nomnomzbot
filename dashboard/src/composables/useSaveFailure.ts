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

import { errorText } from '@/lib/errors';

// A form that stays open when its save is refused: `attempt` says whether the save worked, and `failure`
// holds the reason to show beside the text the person typed.
export function useSaveFailure() {
  const { t } = useI18n();
  const failure = ref<string | undefined>(undefined);

  function clear(): void {
    failure.value = undefined;
  }

  async function attempt<TSaved>(send: () => Promise<TSaved>): Promise<boolean> {
    clear();

    try {
      await send();

      return true;
    } catch (error: unknown) {
      failure.value = errorText(error, t);

      return false;
    }
  }

  return {
    failure,
    clear,
    attempt,
  };
}
