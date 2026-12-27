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

import { computed, ref, toValue, watch, type ComputedRef, type MaybeRefOrGetter, type Ref } from 'vue';

import type { Poll } from '@/api/liveOps';

export type ShownPoll = {
  shown: ComputedRef<Poll | null>;
  // Lets go of an ended poll, so the dialog is free for a new one.
  forget: () => void;
};

// The poll a poll dialog shows: the running one, and after it ends still that one while the dialog is
// open, so its final result is seen.
export function useShownPoll(
  running: MaybeRefOrGetter<Poll | null>,
  polls: MaybeRefOrGetter<readonly Poll[]>,
  open: Ref<boolean>,
) {
  const shownId = ref<string | null>(null);
  const shown = computed<Poll | null>(
    () => toValue(running) ?? toValue(polls).find((poll) => poll.id === shownId.value) ?? null,
  );

  watch(
    () => toValue(running),
    (poll: Poll | null) => {
      if (poll !== null) {
        shownId.value = poll.id;
      } else if (!open.value) {
        shownId.value = null;
      }
    },
    { immediate: true },
  );

  watch(open, (isOpen: boolean) => {
    if (!isOpen) {
      shownId.value = toValue(running)?.id ?? null;
    }
  });

  function forget(): void {
    shownId.value = null;
  }

  return { shown, forget } as const satisfies ShownPoll;
}
