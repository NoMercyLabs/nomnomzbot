<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The lanes under a check or a block: each with its name, what taking it means, its steps (the slot) and a
// button that adds a step at its end. The card fills in the steps, so a card and its lanes nest without a cycle.
import Add from '~icons/nnz/add';
import ChevronRight from '~icons/nnz/chevron-right';
import Minus from '~icons/nnz/remove';
import { computed, type VNode } from 'vue';

import { Button } from '@/components/ui/button';

import { canRemovePath } from './onlyIfLanes';
import type { StepLane } from './stepTree';
import { isUnnamedCase } from './stepWords';

export type ShownLane = {
  lane: StepLane;
  title: string;
  meaning: string | null;
  // Whether the settings of this lane's case step are open.
  open?: boolean;
};

// canAddPath is true for a switch or random block, whose lanes are paths a person adds and removes.
const props = defineProps<{
  lanes: ShownLane[];
  readOnly: boolean;
  canAddPath?: boolean;
}>();

const emit = defineEmits<{
  add: [lane: StepLane, index: number];
  addPath: [];
  removePath: [lane: StepLane];
  // A switch case or random path has settings of its own; its title opens them.
  openHead: [lane: StepLane, index: number];
}>();

const editable = computed(() =>
  props.canAddPath === true && !props.readOnly);
const removable = computed(() =>
  editable.value && canRemovePath(props.lanes.length));

defineSlots<{
  default: (props: { lane: StepLane }) => VNode[];
}>();
</script>

<template>
  <div
    v-for="({ lane, title, meaning, open }, index) in lanes"
    :key="index"
    data-step-lane
    :data-lane-kind="lane.kind"
    class="ml-4 flex flex-col gap-2 border-l-2 pl-4"
  >
    <span class="flex flex-wrap gap-2" :class="lane.head ? 'items-center' : 'items-baseline'">
      <span v-if="lane.head">
        <Button
          data-lane-open
          type="button"
          variant="outline"
          size="sm"
          class="rounded-full text-xs font-semibold aria-pressed:border-primary aria-pressed:bg-muted"
          :aria-pressed="open === true"
          @click="emit('openHead', lane, index)"
        >
          <span>{{ title }}</span>
          <ChevronRight class="size-4" aria-hidden="true" />
        </Button>
      </span>
      <span v-else class="w-fit rounded-full bg-muted px-2.5 py-0.5 text-xs font-semibold">
        {{ title }}
      </span>
      <span v-if="meaning" data-lane-meaning class="text-xs text-muted-foreground">
        {{ meaning }}
      </span>
      <Button
        v-if="removable"
        data-path-remove
        type="button"
        variant="ghost"
        size="icon"
        class="size-6 text-muted-foreground"
        :aria-label="$t('dashboard.pipelines.workbench.lane.removePath', { lane: title })"
        @click="emit('removePath', lane)"
      >
        <Minus class="size-4" aria-hidden="true" />
      </Button>
    </span>
    <slot :lane="lane" />
    <Button
      v-if="!readOnly"
      data-lane-add
      type="button"
      variant="ghost"
      size="sm"
      class="h-auto! min-h-(--btn-h-sm) w-fit max-w-full justify-start py-1.5! text-left leading-5! text-balance whitespace-normal"
      @click="emit('add', lane, index)"
    >
      <Add aria-hidden="true" />
      {{ isUnnamedCase(lane)
        ? $t("dashboard.pipelines.workbench.lane.addHere")
        : $t("dashboard.pipelines.workbench.palette.addTo", { lane: title }) }}
    </Button>
  </div>
  <Button
    v-if="editable"
    data-path-add
    type="button"
    variant="outline"
    size="sm"
    class="ml-4 w-fit"
    @click="emit('addPath')"
  >
    <Add aria-hidden="true" />
    {{ $t("dashboard.pipelines.workbench.lane.addPath") }}
  </Button>
</template>
