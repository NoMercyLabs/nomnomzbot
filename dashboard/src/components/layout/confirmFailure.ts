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

import type { DefaultError, Mutation } from '@tanstack/vue-query';
import { onScopeDispose, ref, watch, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { handlesOwnError, queryClient } from '@/api/queryClient';
import { describeError, holdError, releaseError, wasShown } from '@/lib/errors';

// Why the last confirm failed. The first mutation started after the red button is pressed is the
// dialog's own. When it fails, the reason goes on the dialog's line and the error is held, so no toast
// repeats it; closing the dialog releases it, so a caller that closes without a message still gets one.
export function useConfirmFailure(open: () => boolean) {
  const { t } = useI18n();
  const failure = ref<string | undefined>(undefined);
  let waiting = false;
  let own: Mutation | undefined;
  let held: DefaultError | undefined;

  function reset(): void {
    releaseError(held);
    held = undefined;
    waiting = false;
    own = undefined;
    failure.value = undefined;
  }

  function showFailure(error: DefaultError): void {
    if (wasShown(error)) return;

    held = error;
    holdError(error);
    failure.value = describeError(error, t);
  }

  const stop = queryClient.getMutationCache().subscribe((event) => {
    if (waiting && own === undefined && event.type === 'added') {
      own = event.mutation;

      return;
    }

    if (own === undefined || event.mutation !== own || event.type !== 'updated') return;

    const { action } = event;

    if (action.type !== 'success' && action.type !== 'error') return;

    waiting = false;
    own = undefined;

    if (action.type === 'error' && !handlesOwnError(event.mutation)) {
      showFailure(action.error);
    }
  });

  onScopeDispose(() => {
    stop();
    reset();
  });

  watch(open, reset);

  return {
    failure,
    confirmPressed: () => {
      reset();
      waiting = true;
    },
  } as const satisfies {
    failure: Ref<string | undefined>;
    confirmPressed: () => void;
  };
}
