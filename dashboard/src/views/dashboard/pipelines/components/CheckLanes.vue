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
import type { VNode } from 'vue';

import { Button } from '@/components/ui/button';

import type { StepLane } from './stepTree';

export type ShownLane = {
  lane: StepLane;
  title: string;
  meaning: string | null;
};

defineProps<{
  lanes: ShownLane[];
  readOnly: boolean;
}>();

const emit = defineEmits<{
  add: [lane: StepLane, index: number];
}>();

defineSlots<{
  default: (props: { lane: StepLane }) => VNode[];
}>();
</script>

<template>
  <div
    v-for="({ lane, title, meaning }, index) in lanes"
    :key="index"
    data-step-lane
    :data-lane-kind="lane.kind"
    class="ml-4 flex flex-col gap-2 border-l-2 pl-4"
  >
    <span class="flex flex-wrap items-baseline gap-2">
      <span class="w-fit rounded-full bg-muted px-2.5 py-0.5 text-xs font-semibold">
        {{ title }}
      </span>
      <span v-if="meaning" data-lane-meaning class="text-xs text-muted-foreground">
        {{ meaning }}
      </span>
    </span>
    <slot :lane="lane" />
    <Button
      v-if="!readOnly"
      data-lane-add
      type="button"
      variant="ghost"
      size="sm"
      class="w-fit"
      @click="emit('add', lane, index)"
    >
      <Add aria-hidden="true" />
      {{ $t("dashboard.pipelines.workbench.palette.addTo", { lane: title }) }}
    </Button>
  </div>
</template>
