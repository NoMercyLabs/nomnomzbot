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

import {
  isPollRunning,
  isPredictionRunning,
  usePolls,
  usePredictions,
  type Poll,
  type Prediction,
} from '@/api/liveOps';

import { useCan, useChannelIdWhen } from './useCan';
import { usePanelState } from './usePanelState';

// The poll and the prediction that run now. `state` is 'empty' only when every list this person may read
// has loaded and nothing runs; one that is still loading or failed says so, even while the other one runs.
export function useRunningLiveOps() {
  const { can } = useCan();
  const pollsQuery = usePolls(useChannelIdWhen('live-ops:polls:read'));
  const predictionsQuery = usePredictions(useChannelIdWhen('live-ops:predictions:read'));

  const polls = computed<Poll[]>(() => pollsQuery.data.value ?? []);
  const poll = computed<Poll | null>(() => polls.value.find(isPollRunning) ?? null);
  const prediction = computed<Prediction | null>(
    () => (predictionsQuery.data.value ?? []).find(isPredictionRunning) ?? null,
  );

  const state = usePanelState(
    {
      data: computed(() => [poll.value, prediction.value]),
      // A list the person may not read is never asked for, so it stays pending and does not count.
      isPending: computed(
        () =>
          (can('live-ops:polls:read') && pollsQuery.isPending.value) ||
          (can('live-ops:predictions:read') && predictionsQuery.isPending.value),
      ),
      isError: computed(() => pollsQuery.isError.value || predictionsQuery.isError.value),
    },
    (items) => items.every((item) => item === null),
  );

  // Why `state` is 'error': what the first list that failed said.
  const error = computed<Error | null>(() => pollsQuery.error.value ?? predictionsQuery.error.value);

  function retry(): void {
    if (pollsQuery.isError.value) {
      void pollsQuery.refetch();
    }

    if (predictionsQuery.isError.value) {
      void predictionsQuery.refetch();
    }
  }

  return {
    polls,
    poll,
    prediction,
    state,
    error,
    retry,
  } as const;
}
