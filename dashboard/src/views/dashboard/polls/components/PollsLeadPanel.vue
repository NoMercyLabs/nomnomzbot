<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one lead panel of the page. Each running poll or prediction is a block with large bars and the
// single action it needs next (End, Lock or Resolve); with both running the poll's is the primary one.
// With nothing running it offers Start a poll as the one primary action, with Prediction beside it as an
// outline sibling. The accent lives only here.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { Poll, Prediction } from '@/api/liveOps';
import Countdown from '@/components/layout/Countdown.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import type { PanelState } from '@/composables/usePanelState';
import EndPollConfirm from '@/views/dashboard/home/components/EndPollConfirm.vue';
import LockPredictionConfirm from '@/views/dashboard/home/components/LockPredictionConfirm.vue';

import { pollBars, predictionBars, type LeadBar } from '../pollHistory';

import PollBar from './PollBar.vue';

const props = defineProps<{
  poll: Poll | null;
  prediction: Prediction | null;
  state: PanelState;
  error: Error | null;
}>();

const emit = defineEmits<{
  retry: [];
  startPoll: [];
  startPrediction: [];
  openPrediction: [];
}>();

const MS = 1000;

const { t, n } = useI18n();
const { can } = useCan();

const endOpen = ref(false);
const lockOpen = ref(false);

type LeadBlock = {
  kind: 'poll' | 'prediction';
  title: string;
  bars: LeadBar[];
  // Null when voting is closed and the result is awaited.
  closesAt: number | null;
  // What it needs next is a change; a person who cannot change it only watches.
  canChange: boolean;
};

const predictionOpen = computed(() => props.prediction?.status.toUpperCase() === 'ACTIVE');

// A poll and a prediction can run at the same time; each gets its own block and its own control.
const blocks = computed<LeadBlock[]>(() => {
  const list: LeadBlock[] = [];

  if (props.poll !== null) {
    list.push({
      kind: 'poll',
      title: props.poll.title,
      bars: pollBars(props.poll),
      closesAt: new Date(props.poll.startedAt).getTime() + Number(props.poll.duration) * MS,
      canChange: can('live-ops:polls:write'),
    });
  }

  if (props.prediction !== null) {
    const window = Number(props.prediction.predictionWindow) * MS;

    list.push({
      kind: 'prediction',
      title: props.prediction.title,
      bars: predictionBars(props.prediction),
      closesAt: predictionOpen.value
        ? new Date(props.prediction.createdAt).getTime() + window
        : null,
      canChange: can('live-ops:predictions:write'),
    });
  }

  return list;
});

// One primary button in the panel: while the poll has one, the prediction's is outline.
const predictionVariant = computed<'default' | 'outline'>(() =>
  props.poll !== null && can('live-ops:polls:write')
    ? 'outline'
    : 'default',
);

function detail(block: LeadBlock, bar: LeadBar): string {
  const parts = [
    t('dashboard.polls.votes', { count: bar.votes, shown: n(bar.votes) }),
    n(bar.percent / 100, { style: 'percent', maximumFractionDigits: 3 }),
  ];

  if (block.kind === 'prediction') {
    parts.push(t('dashboard.polls.points', { count: bar.points, shown: n(bar.points) }));
  }

  return parts.join(' · ');
}

// What runs always shows; the panel is loading, failed or idle only when nothing is known to run.
const panelState = computed<PanelState>(() =>
  blocks.value.length > 0 || props.state === 'empty'
    ? 'ready'
    : props.state);
</script>

<template>
  <PanelCard
    tier="lead"
    :title="t('dashboard.polls.lead.title')"
    pad
    :state="panelState"
    :error-text="t('dashboard.polls.error')"
    :error="error"
    @retry="emit('retry')"
  >
    <div v-if="blocks.length > 0" data-lead="running" class="flex flex-col gap-6">
      <section
        v-for="block in blocks"
        :key="block.kind"
        class="flex flex-col gap-4 not-first:border-t not-first:border-border not-first:pt-6"
      >
        <div class="flex flex-col gap-1">
          <div class="flex items-baseline justify-between gap-3">
            <span class="text-xs text-muted-foreground">
              {{ t(`dashboard.polls.kind.${block.kind}`) }}
            </span>
            <span v-if="block.closesAt !== null" class="text-sm font-medium tabular-nums">
              <Countdown :target="block.closesAt" :label="block.title" />
            </span>
            <span v-else class="text-sm text-muted-foreground">
              {{ t('dashboard.polls.lead.locked') }}
            </span>
          </div>
          <span class="text-lg font-semibold text-balance">{{ block.title }}</span>
        </div>
        <ul class="flex flex-col gap-3">
          <li v-for="bar in block.bars" :key="bar.id" class="flex flex-col gap-1.5">
            <div class="flex flex-wrap items-baseline justify-between gap-x-3 text-sm">
              <span
                class="text-balance"
                :class="bar.leading ? 'font-medium' : 'text-muted-foreground'"
              >
                {{ bar.title }}
              </span>
              <span class="ml-auto whitespace-nowrap text-muted-foreground tabular-nums">
                {{ detail(block, bar) }}
              </span>
            </div>
            <PollBar size="lg" :tone="bar.leading ? 'accent' : 'muted'" :percent="bar.percent" />
          </li>
        </ul>
        <div v-if="block.canChange" class="flex flex-wrap gap-2">
          <Button
            v-if="block.kind === 'poll'"
            data-lead-end
            @click="endOpen = true"
          >
            {{ t('dashboard.polls.lead.endPoll') }}
          </Button>
          <template v-else-if="predictionOpen">
            <Button
              data-lead-lock
              :variant="predictionVariant"
              @click="lockOpen = true"
            >
              {{ t('dashboard.polls.lead.lock') }}
            </Button>
            <Button variant="ghost" @click="emit('openPrediction')">
              {{ t('dashboard.polls.lead.details') }}
            </Button>
          </template>
          <Button
            v-else
            data-lead-resolve
            :variant="predictionVariant"
            @click="emit('openPrediction')"
          >
            {{ t('dashboard.polls.lead.resolve') }}
          </Button>
        </div>
      </section>
      <InlineNotice v-if="state === 'error'"
                    tone="error"
                    :error="error"
                    compact
                    @retry="emit('retry')"
      >
        {{ t('dashboard.polls.error') }}
      </InlineNotice>
    </div>
    <div v-else data-lead="empty" class="flex flex-col gap-3">
      <p class="text-sm text-muted-foreground">{{ t('dashboard.polls.lead.idle') }}</p>
      <div class="flex flex-wrap gap-2">
        <Button
          v-if="can('live-ops:polls:write')"
          data-lead-start="poll"
          variant="default"
          @click="emit('startPoll')"
        >
          {{ t('dashboard.polls.lead.startPoll') }}
        </Button>
        <Button
          v-if="can('live-ops:predictions:write')"
          data-lead-start="prediction"
          :variant="can('live-ops:polls:write') ? 'outline' : 'default'"
          @click="emit('startPrediction')"
        >
          {{ t('dashboard.polls.lead.startPrediction') }}
        </Button>
      </div>
    </div>
  </PanelCard>
  <EndPollConfirm v-model:open="endOpen" :poll="poll" />
  <LockPredictionConfirm v-model:open="lockOpen" :prediction="prediction" />
</template>
