<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The whole pipeline as one plain sentence, with the order the steps run in under it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { StepNode } from './stepTree';
import { pipelineSummary } from './pipelineSummary';
import type { StartSource } from './stepWords';

const props = defineProps<{
  tree: StepNode[];
  sources: StartSource[];
}>();

const { t, te } = useI18n();

const summary = computed(() =>
  pipelineSummary(props.tree, props.sources, { t, te }));
</script>

<template>
  <section data-pipeline-summary class="flex flex-col gap-2 rounded-lg border bg-muted/40 p-3 text-sm">
    <p data-pipeline-sentence>{{ summary.sentence }}</p>
    <ol v-if="summary.outline.length > 0" data-pipeline-outline class="flex flex-col gap-0.5 text-muted-foreground">
      <li
        v-for="line in summary.outline"
        :key="line.number"
        data-outline-line
        :style="{ paddingInlineStart: `${line.depth}rem` }"
      >
        <span class="tabular-nums">{{ line.number }}</span>
        {{ line.text }}
      </li>
    </ol>
  </section>
</template>
