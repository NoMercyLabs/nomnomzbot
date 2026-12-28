<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The poll and prediction row of Quick actions: each running one with its time, or the offer to start one.
// list-order: at most two rows in a fixed place, the poll before the prediction.
import { useI18n } from 'vue-i18n';

import Countdown from '@/components/layout/Countdown.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCan } from '@/composables/useCan';
import type { PanelState } from '@/composables/usePanelState';
import BarChart from '~icons/nnz/bar-chart';

import type { Running } from './quickPollRow';

defineProps<{
  running: Running[];
  state: PanelState;
  error: Error | null;
}>();

const emit = defineEmits<{
  retry: [];
  openPoll: [];
  openPrediction: [];
}>();

const { t } = useI18n();
const { can } = useCan();
</script>

<template>
  <div data-quick-row="poll">
    <div v-if="running.length > 0" class="[&>*+*]:border-t [&>*+*]:border-foreground/10">
      <SummaryRow
        v-for="row in running"
        :key="row.kind"
        :title="row.title"
        :detail="t(`dashboard.home.quick.${row.kind}Running`)"
      >
        <template #leading><BarChart class="size-5 text-muted-foreground" /></template>
        <template #end>
          <span class="text-sm font-medium">
            <Countdown v-if="row.target !== null" :target="row.target" :label="row.title" />
            <template v-else>{{ t('dashboard.home.quick.locked') }}</template>
          </span>
        </template>
        <template #trailing>
          <Button v-if="row.kind === 'poll'" variant="ghost" size="sm" @click="emit('openPoll')">
            {{ t('dashboard.home.quick.pollOpen') }}
          </Button>
          <Button v-else variant="ghost" size="sm" @click="emit('openPrediction')">
            {{ t('dashboard.home.quick.predictionOpen') }}
          </Button>
        </template>
      </SummaryRow>
    </div>
    <!-- One of the two can still load or fail while the other one runs, so this stands under the running rows. -->
    <Skeleton v-if="state === 'loading'" class="h-11 rounded-lg" />
    <InlineNotice
      v-else-if="state === 'error'"
      tone="error"
      :error="error"
      compact
      class="px-(--row-pad-x) py-2"
      @retry="emit('retry')"
    >
      {{ t('dashboard.home.quick.pollError') }}
    </InlineNotice>
    <SummaryRow
      v-else-if="state === 'empty'"
      :title="t('dashboard.home.quick.pollTitle')"
      :detail="t('dashboard.home.quick.pollNone')"
    >
      <template #leading><BarChart class="size-5 text-muted-foreground" /></template>
      <template #trailing>
        <Button
          v-if="can('live-ops:polls:write')"
          data-start-poll
          variant="outline"
          size="sm"
          @click="emit('openPoll')"
        >
          {{ t('dashboard.home.quick.pollStart') }}
        </Button>
        <Button
          v-if="can('live-ops:predictions:write')"
          data-start-prediction
          variant="outline"
          size="sm"
          @click="emit('openPrediction')"
        >
          {{ t('dashboard.home.quick.predictionStart') }}
        </Button>
      </template>
    </SummaryRow>
  </div>
</template>
