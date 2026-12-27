<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Runs view of the Workbench (mockup 5-workbench #runs-view): the stored runs of this pipeline, newest first.
// A run opens in place to show what each of its steps did; only one is open at a time.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDown from '~icons/nnz/chevron-down';

import { usePipelineRuns, type PipelineRun } from '@/api/pipelineRuns';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { lookup } from '@/lib/array';
import { statusKey } from '@/lib/text';
import { agoText, durationText } from '@/lib/time';

import RunSteps from './RunSteps.vue';

const props = defineProps<{
  channelId: string | null;
  pipelineId: string | null;
}>();

const page = 'dashboard.pipelines.workbench';

// The outcomes the bot stores (PipelineExecution.Status). "unknown" is what a run stopped at a limit was
// stored as before "limit_reached".
const TONES = {
  completed: 'ok',
  stopped: 'ok',
  failed: 'bad',
  partially_failed: 'bad',
  timed_out: 'bad',
  canceled: 'off',
  suspended: 'attention',
  limit_reached: 'bad',
  unknown: 'bad',
} as const satisfies Record<string, StatusTone>;

const { t, te, locale } = useI18n();

const runs = usePipelineRuns(() => props.channelId, () => props.pipelineId);
const open = ref<string | null>(null);

const list = computed<PipelineRun[]>(() =>
  (runs.data.value?.pages ?? []).flatMap((part) => part.runs));

const state = computed<PanelState>(() => {
  if (runs.isPending.value)
    return 'loading';

  if (runs.isError.value)
    return 'error';

  return list.value.length > 0
    ? 'ready'
    : 'empty';
});

function toneOf(run: PipelineRun): StatusTone {
  return lookup(TONES, statusKey(run.status)) ?? 'off';
}

// An outcome the bot adds later shows as the bot names it, never as a missing word.
function statusText(run: PipelineRun): string {
  const key = `${page}.runs.status.${statusKey(run.status)}`;

  return te(key)
    ? t(key)
    : run.status;
}

function whenText(run: PipelineRun): string {
  return t(`${page}.runs.when`, {
    ago: agoText(run.startedAt, new Date(), locale.value),
    length: durationText(Number(run.durationMs), locale.value),
  });
}

function toggle(id: string, isOpen: boolean): void {
  open.value = isOpen
    ? id
    : null;
}
</script>

<template>
  <PanelCard
    data-runs
    class="min-w-0 flex-1"
    :title="$t(`${page}.runs.title`)"
    :description="$t(`${page}.runs.description`)"
    :state="state"
    :empty-text="$t(`${page}.runs.empty`)"
    :error-text="$t(`${page}.runs.error`)"
    :error="runs.error.value"
    @retry="runs.refetch()"
  >
    <ul class="grid gap-2 p-4">
      <li v-for="run in list" :key="String(run.id)">
        <Collapsible
          data-run
          :open="open === String(run.id)"
          class="rounded-md border"
          @update:open="(isOpen: boolean) => toggle(String(run.id), isOpen)"
        >
          <CollapsibleTrigger
            class="group flex w-full items-center gap-3 rounded-md px-3 py-2 text-left hover:bg-muted/50"
          >
            <StatusBadge :tone="toneOf(run)" :label="statusText(run)" class="text-xs" />
            <Badge v-if="run.triggerKind === 'test_run'" data-run-test variant="outline" class="text-xs">
              {{ $t(`${page}.runs.testRun`) }}
            </Badge>
            <Badge v-if="run.triggerKind === 'manual_live'" data-run-live variant="outline" class="text-xs">
              {{ $t(`${page}.runs.manualLive`) }}
            </Badge>
            <span class="grid min-w-0 flex-1">
              <span class="truncate text-sm text-muted-foreground">{{ whenText(run) }}</span>
              <span v-if="run.errorMessage" class="truncate text-xs text-destructive">{{ run.errorMessage }}</span>
            </span>
            <ChevronDown
              aria-hidden="true"
              class="size-4 flex-none transition-transform group-data-[state=open]:rotate-180"
            />
          </CollapsibleTrigger>
          <CollapsibleContent class="border-t px-3 py-2">
            <RunSteps :channel-id="channelId" :run-id="String(run.id)" />
          </CollapsibleContent>
        </Collapsible>
      </li>
    </ul>
    <template v-if="runs.hasNextPage.value" #footer>
      <Button
        data-runs-older
        variant="outline"
        size="sm"
        :disabled="runs.isFetchingNextPage.value"
        @click="runs.fetchNextPage()"
      >
        {{ $t(`${page}.runs.older`) }}
      </Button>
    </template>
  </PanelCard>
</template>
