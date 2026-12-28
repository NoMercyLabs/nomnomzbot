<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// One lead panel for what runs now (or the Start a poll action), then the history of Twitch polls,
// predictions and the bot's own chat polls as quiet cards. Polls nobody voted on fold into one line.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { usePollHistory, type PollHistoryItem } from '@/api/liveOps';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useCan } from '@/composables/useCan';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useRunningLiveOps } from '@/composables/useRunningLiveOps';
import { useShownPoll } from '@/composables/useShownPoll';
import PollDialog from '@/views/dashboard/home/components/PollDialog.vue';
import PredictionDialog from '@/views/dashboard/home/components/PredictionDialog.vue';

import ChevronDown from '~icons/nnz/chevron-down';

import PollHistoryCard from './components/PollHistoryCard.vue';
import PollsLeadPanel from './components/PollsLeadPanel.vue';
import { filterByKind, historyKinds, splitByVotes, type HistoryKind } from './pollHistory';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const history = usePollHistory(channelId);
const kind = useLocalStorage<HistoryKind>('nnz.polls.kind', 'all', {
  serializer: {
    read: (raw: string): HistoryKind => historyKinds.find((value) => value === raw) ?? 'all',
    write: (value: HistoryKind): string => value,
  },
});

const pollOpen = ref(false);
const predictionOpen = ref(false);
const showEmpty = ref(false);

const {
  polls,
  poll: runningPoll,
  prediction: runningPrediction,
  state: runningState,
  error: runningError,
  retry: retryRunning,
} = useRunningLiveOps();

const dialogPoll = useShownPoll(runningPoll, polls, pollOpen);
const shownPoll = dialogPoll.shown;

// The lead panel shows what runs, says that it could not find out, or offers a start; with nothing running and
// no start allowed it is empty.
const showLead = computed(
  () =>
    runningPoll.value !== null ||
    runningPrediction.value !== null ||
    runningState.value === 'error' ||
    can('live-ops:polls:write') ||
    can('live-ops:predictions:write'),
);

const kindOptions = computed(() =>
  historyKinds.map((value) => ({
    value,
    label: t(`dashboard.polls.kinds.${value}`),
  })),
);

type HistorySort = 'created' | 'name' | 'votes';

// Newest first until a person picks another order.
const sort = useListSortControl<HistorySort>('polls-history', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'votes',
    label: t('listSort.keys.votes'),
    newestFirst: true,
  },
]);

// The running one is the lead panel's; it joins the history when it ends.
const finished = computed<PollHistoryItem[]>(() => {
  const runningIds = [runningPoll.value?.id, runningPrediction.value?.id];
  const shown = filterByKind(history.data.value ?? [], kind.value).filter(
    (item) => !runningIds.includes(item.id),
  );

  return sort.sorted(shown, (item, key) => {
    switch (key) {
      case 'name':
        return item.title;
      case 'votes':
        return Number(item.totalVotes);
      case 'created':
        return Date.parse(item.startedAt);
    }
  });
});
const split = computed(() => splitByVotes(finished.value));
const state = usePanelState(history, () =>
  finished.value.length === 0);
// A kind with no rows, or a first poll that still runs, is not the same as "no polls yet".
const emptyText = computed(() =>
  (history.data.value ?? []).length > 0
    ? t('dashboard.polls.noneShown')
    : t('dashboard.polls.empty'));
const filtered = computed(() =>
  kind.value !== 'all' && (history.data.value ?? []).length > 0);
</script>

<template>
  <PageHeader :title="t('dashboard.polls.title')" />
  <PageBody>
    <PollsLeadPanel
      v-if="showLead"
      :poll="runningPoll"
      :prediction="runningPrediction"
      :state="runningState"
      :error="runningError"
      @retry="retryRunning"
      @start-poll="pollOpen = true"
      @start-prediction="predictionOpen = true"
      @open-prediction="predictionOpen = true"
    />
    <PanelCard
      v-if="can('live-ops:polls:read')"
      bare
      :title="t('dashboard.polls.historyTitle')"
      :state="state"
      :empty-text="emptyText"
      :empty-kind="filtered ? 'filtered' : 'none'"
      can-clear-filters
      @clear-filters="kind = 'all'"
      :error-text="t('dashboard.polls.error')"
      :error="history.error.value"
      @retry="history.refetch()"
    >
      <template #actions>
        <div class="flex flex-wrap items-center justify-end gap-2">
          <SegmentedControl
            v-model="kind"
            :label="t('dashboard.polls.filterLabel')"
            :options="kindOptions"
          />
          <ListSort v-bind="sort.control.value" :row-count="finished.length" />
        </div>
      </template>
      <div class="flex flex-col gap-3">
        <ul class="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
          <PollHistoryCard
            v-for="item in split.voted"
            :key="`${item.kind}:${item.id}`"
            :item="item"
          />
        </ul>
        <div v-if="split.empty.length > 0" class="flex flex-col gap-3">
          <Button
            data-zero-votes-toggle
            variant="ghost"
            size="sm"
            class="self-start"
            :aria-expanded="showEmpty"
            @click="showEmpty = !showEmpty"
          >
            {{ t("dashboard.polls.noVotes", { count: split.empty.length }) }}
            <ChevronDown class="transition-transform" :class="showEmpty ? 'rotate-180' : ''" />
          </Button>
          <ul v-if="showEmpty" class="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            <PollHistoryCard
              v-for="item in split.empty"
              :key="`${item.kind}:${item.id}`"
              :item="item"
            />
          </ul>
        </div>
      </div>
    </PanelCard>
    <PollDialog v-model:open="pollOpen" :poll="shownPoll" @new-poll="dialogPoll.forget" />
    <PredictionDialog v-model:open="predictionOpen" :prediction="runningPrediction" />
  </PageBody>
</template>
