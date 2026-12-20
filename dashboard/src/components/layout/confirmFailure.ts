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

import { onScopeDispose, ref, watch, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { queryClient } from '@/api/queryClient';
import { errorText } from '@/lib/errors';

// Why the last confirm failed. After the red button is pressed, the first mutation that fails while the
// dialog is open is the one it started: the dialog puts the reason on its own error line and claims the
// error, so no toast says it a second time. Pressing again or reopening clears the line.
export function useConfirmFailure(open: () => boolean) {
  const { t } = useI18n();
  const failure = ref<string | undefined>(undefined);
  let waiting = false;

  const stop = queryClient.getMutationCache().subscribe((event) => {
    if (!waiting || event.type !== 'updated' || event.action.type !== 'error') return;

    waiting = false;
    failure.value = errorText(event.action.error, t);
  });

  onScopeDispose(stop);

  watch(open, () => {
    waiting = false;
    failure.value = undefined;
  });

  return {
    failure,
    confirmPressed: () => {
      waiting = true;
      failure.value = undefined;
    },
  } as const satisfies {
    failure: Ref<string | undefined>;
    confirmPressed: () => void;
  };
}
