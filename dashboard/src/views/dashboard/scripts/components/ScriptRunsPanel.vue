<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The test runs made on this page since it opened, newest first. The bot keeps no run table, so a reload clears them.
// A failed run opens its dialog; a run that worked is only listed.
import { useLocalStorage } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import FilterBar from '@/components/layout/FilterBar.vue';
import type { FilterOption } from '@/components/layout/filterOption';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useTime } from '@/composables/useTime';

import { matchesRunFilter, type RunFilter, type SessionRun } from './sessionRun';

const props = defineProps<{ runs: SessionRun[] }>();

defineEmits<{ open: [run: SessionRun] }>();

const { t } = useI18n();
const clock = useTime();
const filter = useLocalStorage<RunFilter>('nnz.scripts.runFilter', 'all');

const options = computed<FilterOption[]>(() =>
  (['all', 'failed', 'tests'] as const).map((value) => ({
    value,
    label: t(`dashboard.scripts.runs.filter.${value}`),
  }) as const satisfies FilterOption),
);
const shown = computed<SessionRun[]>(() =>
  props.runs.filter((run) => matchesRunFilter(run, filter.value)),
);
const state = computed<'ready' | 'empty'>(() =>
  shown.value.length > 0
    ? 'ready'
    : 'empty',
);
const emptyText = computed<string>(() =>
  t(props.runs.length === 0
    ? 'dashboard.scripts.runs.empty'
    : 'dashboard.scripts.runs.noMatch'),
);

function timeOf(run: SessionRun): string {
  return clock.timeSeconds(run.at);
}
</script>

<template>
  <PanelCard
    data-slot="script-runs"
    class="flex-1"
    :title="$t('dashboard.scripts.runs.title')"
    :description="$t('dashboard.scripts.runs.count', { count: runs.length })"
    :state="state"
    :empty-text="emptyText"
    :empty-kind="runs.length === 0 ? 'none' : 'filtered'"
    can-clear-filters
    @clear-filters="filter = 'all'"
  >
    <template #actions>
      <FilterBar
        v-model="filter"
        :label="$t('dashboard.scripts.runs.filter.label')"
        :options="options"
      />
    </template>
    <ul class="grid gap-1">
      <li v-for="run in shown" :key="run.id" data-run-row>
        <component
          :is="run.result.success ? 'div' : 'button'"
          :type="run.result.success ? undefined : 'button'"
          class="flex w-full items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-2 text-left text-sm"
          :class="run.result.success ? '' : 'pressable-edge cursor-pointer hover:bg-foreground/5'"
          @click="run.result.success ? undefined : $emit('open', run)"
        >
          <span class="grid min-w-0 flex-1 gap-0.5">
            <StatusBadge
              :tone="run.result.success ? 'ok' : 'bad'"
              :label="
                $t(
                  run.result.success
                    ? 'dashboard.scripts.list.worked'
                    : 'dashboard.scripts.list.failed',
                )
              "
              class="font-medium"
            />
            <span data-run-name class="truncate">{{ run.scriptName }}</span>
            <span class="truncate text-xs text-muted-foreground">
              {{
                run.trigger
                  ? $t('dashboard.scripts.runs.line', { time: timeOf(run), trigger: run.trigger })
                  : timeOf(run)
              }}
            </span>
          </span>
          <span class="flex-none text-xs text-muted-foreground tabular-nums">{{
            $t('dashboard.scripts.runs.ms', { ms: run.result.durationMs })
          }}</span>
        </component>
      </li>
    </ul>
  </PanelCard>
</template>
