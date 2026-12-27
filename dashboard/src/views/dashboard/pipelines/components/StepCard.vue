<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One step on the canvas (5-workbench.html:58-108). The shape says what it is: a circle runs an action, a
// diamond is a check that splits the flow into lanes. A check's lanes hold their own numbered steps (3.1, 3.2),
// and each lane ends in a button that adds a step to it.
import CornerDownRight from '~icons/nnz/arrow-forward-down';
import ChevronDown from '~icons/nnz/chevron-down';
import GrabDots from '~icons/nnz/grab-dots';
import StopSign from '~icons/nnz/stop-sign';
import { computed, inject, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { useLocalizedText } from '@/composables/useLocalizedText';

import CheckLanes, { type ShownLane } from './CheckLanes.vue';
import { isOnlyIf, onlyIfLanes, PATH_BLOCKS } from './onlyIfLanes';
import type { Spot } from './stepEdits';
import { stepProblems } from './stepFields';
import { actionIcon, blockIcon } from './stepIcons';
import { runOf, type RunMarks, type StepRunState } from './stepRun';
import {
  FOLD_ALL,
  headKey,
  type MoveDirection,
  type StepLane,
  type StepNode,
} from './stepTree';
import { vLaneDrag, type LaneDrag } from './useStepDrag';
import {
  conditionSentence,
  laneMeaning,
  laneTitle,
  missingFields,
  runEnd,
  stepSentence,
  stepSetting,
  stepTitle,
} from './stepWords';

const props = defineProps<{
  node: StepNode;
  selectedKey: string | null;
  descriptors: ReadonlyMap<string, PipelineActionDescriptor>;
  readOnly: boolean;
  // The last test run, while it is shown; null shows no run marks.
  marks: RunMarks | null;
}>();

// addTo names the lane in words, so the palette can say where the step goes.
const emit = defineEmits<{
  select: [key: string];
  addTo: [lane: StepLane, label: string];
  // A path asked for on a switch or random block (its id), or taken away (the id of the path's case step).
  addPath: [blockId: string];
  removePath: [caseId: string];
  move: [id: string, spot: Spot];
  nudge: [id: string, direction: MoveDirection];
}>();

const { t, te } = useI18n();
const text = useLocalizedText();

const step = computed(() => props.node.step);
const isBlock = computed(() => step.value.block_kind !== null);
const descriptor = computed(() =>
  isBlock.value
    ? undefined
    : props.descriptors.get(step.value.action.type),
);

const icon = computed(() =>
  step.value.block_kind === null
    ? actionIcon(descriptor.value?.category.key)
    : blockIcon(step.value.block_kind),
);

const title = computed(() => stepTitle(step.value, { t, te }));
const sentence = computed(() => stepSentence(descriptor.value, text));
const condition = computed(() =>
  step.value.condition
    ? conditionSentence(step.value.condition, { t, te })
    : null,
);
const setting = computed(() =>
  stepSetting(step.value, descriptor.value, { t, te }));
const missing = computed(() => missingFields(step.value, descriptor.value, { t, te }));
// The first thing wrong with a set field; an empty required field is already said by the "Not set up yet" line.
const problem = computed(() =>
  missing.value.length > 0
    ? null
    : (stepProblems(step.value, descriptor.value, { t, te })[0]?.message ?? null));
const selected = computed(() => props.node.key === props.selectedKey);

const run = computed(() =>
  props.marks === null
    ? null
    : runOf(props.marks, step.value.id));
const runTone = {
  done: 'ok',
  failed: 'bad',
  skipped: 'off',
} as const satisfies Record<StepRunState, StatusTone>;

// The lane a check took in the run, in the words of that lane.
const taken = computed(() => {
  const index = props.node.lanes.findIndex(
    (lane) => lane.branch !== null && lane.branch === run.value?.branch,
  );

  return index === -1
    ? null
    : laneName(props.node.lanes[index]!, index);
});

function laneName(lane: StepLane, index: number): string {
  return laneTitle(lane, index, { t, te });
}

// A plain step with its own check shows the Yes and No of that check; adding to one makes it a real check.
const onlyIf = computed(() => isOnlyIf(step.value));
const lanes = computed(() =>
  onlyIf.value
    ? onlyIfLanes(step.value)
    : props.node.lanes);
const shownLanes = computed(() =>
  lanes.value.map((lane, index) =>
    ({
      lane,
      title: laneName(lane, index),
      meaning: laneMeaning(lane, onlyIf.value, { t, te }),
      open: props.selectedKey === headKey(props.node.key, index),
    }) as const satisfies ShownLane));

function openHead(_lane: StepLane, index: number): void {
  emit('select', headKey(props.node.key, index));
}

const ends = computed(() => runEnd(step.value, { t, te }));

// Each card folds its own lanes; the page's fold-all sets every card at once.
const foldAll = inject(FOLD_ALL, ref(false));
const folded = ref(foldAll.value);

watch(foldAll, (all: boolean) => {
  folded.value = all;
});

const foldLabel = computed(() => {
  const action = folded.value
    ? 'open'
    : 'close';

  return t(`dashboard.pipelines.workbench.fold.${action}`, { number: props.node.number });
});

// Each lane takes drops; a viewer without write access has none.
function dragOf(lane: StepLane) {
  return {
    parentId: lane.parentId,
    branch: lane.branch,
    enabled: !props.readOnly,
    onMove: (id: string, spot: Spot) =>
      emit('move', id, spot),
  } as const satisfies LaneDrag;
}

function nudge(direction: MoveDirection): void {
  if (step.value.id) {
    emit('nudge', step.value.id, direction);
  }
}

const hasPaths = computed(() =>
  PATH_BLOCKS.some((kind) =>
    kind === step.value.block_kind));

function addPath(): void {
  if (step.value.id) {
    emit('addPath', step.value.id);
  }
}

function removePath(lane: StepLane): void {
  if (lane.head?.id) {
    emit('removePath', lane.head.id);
  }
}

function addTo(lane: StepLane, index: number): void {
  emit(
    'addTo',
    lane,
    t('dashboard.pipelines.workbench.palette.target', {
      lane: laneName(lane, index),
      number: props.node.number,
    }),
  );
}
</script>

<template>
  <li data-step :data-step-id="step.id" :data-step-number="node.number" class="flex flex-col gap-2">
    <div class="flex items-start gap-1">
      <button
        type="button"
        class="flex min-w-0 flex-1 items-start gap-3 rounded-lg border p-3 text-left transition-colors focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none"
        :class="[
          selected
            ? 'border-ring bg-sidebar-accent text-sidebar-accent-foreground'
            : 'bg-card hover:bg-muted/50',
          run?.state === 'skipped' && 'border-dashed border-input',
        ]"
        :aria-pressed="selected"
        @click="emit('select', node.key)"
      >
        <span
          class="grid size-8 shrink-0 place-items-center bg-muted"
          :class="isBlock ? 'rotate-45 rounded-sm' : 'rounded-full'"
          aria-hidden="true"
        >
          <component :is="icon" class="size-4" :class="isBlock && '-rotate-45'" />
        </span>
        <span class="flex min-w-0 flex-1 flex-col gap-0.5">
          <span class="flex items-baseline gap-2">
            <span class="min-w-5 text-xs text-muted-foreground tabular-nums">{{ node.number }}</span>
            <span data-step-title class="font-medium">{{ title }}</span>
          </span>
          <span v-if="sentence" class="text-sm text-muted-foreground">{{ sentence }}</span>
          <span v-if="setting" data-step-detail class="truncate text-sm">{{ setting }}</span>
          <span
            v-if="condition"
            data-step-condition
            class="flex items-center gap-1.5 text-xs text-muted-foreground"
          >
            <span v-if="onlyIf" class="size-2 shrink-0 rotate-45 border border-current" aria-hidden="true" />
            {{ condition }}
          </span>
          <span v-if="ends" data-step-stops class="flex items-center gap-1.5 text-xs font-medium">
            <StopSign class="size-3.5 shrink-0" aria-hidden="true" />
            {{ ends }}
          </span>
          <span
            v-if="missing.length > 0"
            data-step-missing
            class="text-xs font-medium text-destructive"
          >
            {{
              $t("dashboard.pipelines.workbench.notSetUp", {
                fields: missing.join(", "),
                count: missing.length,
              })
            }}
          </span>
          <StatusBadge
            v-if="problem"
            data-step-problem
            tone="bad"
            :label="problem"
            class="self-start"
          />
          <template v-if="run">
            <span v-if="run.error" data-run-error class="text-xs wrap-break-word text-destructive">{{
              run.error
            }}</span>
            <span v-else-if="run.output" data-run-output class="text-xs wrap-break-word">{{
              run.output
            }}</span>
            <span v-if="taken" data-run-taken class="text-xs text-muted-foreground">
              {{ $t("dashboard.pipelines.workbench.run.took", { lane: taken }) }}
            </span>
            <span
              v-if="run.iterations !== null"
              data-run-rounds
              class="text-xs text-muted-foreground"
            >
              {{ $t("dashboard.pipelines.workbench.run.rounds", { count: run.iterations }) }}
            </span>
          </template>
        </span>
        <StatusBadge
          v-if="run"
          data-run-state
          :data-state="run.state"
          :tone="runTone[run.state]"
          :label="$t(`dashboard.pipelines.workbench.run.${run.state}`)"
          class="text-xs"
        />
      </button>
      <!-- The only drag source, so the fields and buttons on a card keep working. Alt and the arrows move it. -->
      <Button
        v-if="!readOnly"
        data-step-handle
        type="button"
        variant="ghost"
        size="icon"
        class="cursor-grab touch-none text-muted-foreground active:cursor-grabbing"
        :aria-label="$t('dashboard.pipelines.workbench.drag.handle', { number: node.number })"
        :title="$t('dashboard.pipelines.workbench.drag.hint')"
        aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown Alt+ArrowLeft Alt+ArrowRight"
        @keydown.alt.up.prevent="nudge('up')"
        @keydown.alt.down.prevent="nudge('down')"
        @keydown.alt.left.prevent="nudge('left')"
        @keydown.alt.right.prevent="nudge('right')"
      >
        <GrabDots class="size-5" aria-hidden="true" />
      </Button>
      <Button
        v-if="lanes.length > 0"
        data-check-fold
        type="button"
        variant="ghost"
        size="icon"
        class="text-muted-foreground"
        :aria-expanded="!folded"
        :aria-label="foldLabel"
        @click="folded = !folded"
      >
        <ChevronDown class="size-5 transition-transform" :class="folded && '-rotate-90'" aria-hidden="true" />
      </Button>
    </div>
    <CheckLanes
      v-if="!folded"
      v-slot="{ lane }"
      :lanes="shownLanes"
      :read-only="readOnly"
      :can-add-path="hasPaths"
      @add="addTo"
      @add-path="addPath"
      @remove-path="removePath"
      @open-head="openHead"
    >
      <!-- Always rendered, so a step can be dropped into a lane that has none yet. An "only if" lane holds no
           steps of its own until a step is added through its button. -->
      <ol v-if="!onlyIf" v-lane-drag="dragOf(lane)" class="flex flex-col gap-2">
        <StepCard
          v-for="child in lane.nodes"
          :key="child.key"
          :node="child"
          :selected-key="selectedKey"
          :descriptors="descriptors"
          :read-only="readOnly"
          :marks="marks"
          @select="emit('select', $event)"
          @add-to="(lane, label) => emit('addTo', lane, label)"
          @add-path="emit('addPath', $event)"
          @remove-path="emit('removePath', $event)"
          @move="(id, spot) => emit('move', id, spot)"
          @nudge="(id, direction) => emit('nudge', id, direction)"
        />
        <li
          v-if="lane.nodes.length === 0"
          data-lane-empty
          class="flex items-center gap-2 text-xs text-muted-foreground"
        >
          <CornerDownRight class="size-4" aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.lane.empty") }}
        </li>
      </ol>
    </CheckLanes>
  </li>
</template>

<style scoped>
/* The drop marker: the card being dragged shrinks to one line at the place it would land, in the one accent. */
.step-ghost {
  block-size: 0.25rem;
  overflow: hidden;
  border-radius: 9999px;
  background: var(--ring);
}

.step-ghost > * {
  visibility: hidden;
}

.step-chosen {
  opacity: 0.6;
}
</style>
