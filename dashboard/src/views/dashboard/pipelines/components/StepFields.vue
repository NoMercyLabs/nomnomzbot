<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of one action or block, laid out as the bot describes them: the plain ones in order, then the box on
// stream as a preview, then the rarely touched ones folded together.
import { computed, ref } from 'vue';

import type { OptionContext } from '@/api/pipelines';
import FoldedSection from '@/components/layout/FoldedSection.vue';
import type { JsonValue } from '@/lib/json';

import PlacementField from './PlacementField.vue';
import StepField, { type EarlierOption } from './StepField.vue';
import { type FieldRow, settingsAfter, type StepProblem } from './stepFields';

const props = defineProps<{
  rows: FieldRow[];
  // Makes the fields of another step new components, so no draft carries over.
  keyPrefix: string;
  context?: OptionContext;
  earlier?: EarlierOption[];
  variables?: string[];
  eventType?: string;
  // The step's problems; each shows under its own field.
  problems?: StepProblem[];
}>();

function problemOf(row: FieldRow): string | undefined {
  return props.problems?.find((problem) => problem.field === row.name)?.message;
}

const emit = defineEmits<{
  change: [row: FieldRow, written: Record<string, JsonValue | undefined>];
}>();

const PLACED = ['x', 'y', 'width', 'height'] as const;

// The preview needs all four; a half-described box stays four plain fields.
const placement = computed<FieldRow[]>(() => {
  const found = props.rows.filter((row) => row.group === 'placement');

  return PLACED.every((name) => found.some((row) => row.name === name))
    ? found
    : [];
});
const more = computed(() => props.rows.filter((row) => row.group === 'more'));
const plain = computed(() =>
  props.rows.filter((row) => row.group !== 'more' && !placement.value.includes(row)));

const open = ref(false);
const summary = computed(() =>
  more.value
    .filter((row) => row.value !== undefined && row.value !== '')
    .map((row) =>
      `${row.label}: ${row.choices.find((choice) => choice.value === row.value)?.label ?? String(row.value)}`)
    .join(' · '));

function edit(row: FieldRow, value: JsonValue | undefined): void {
  emit('change', row, settingsAfter(props.rows, row, value));
}

function place(written: Record<string, JsonValue | undefined>): void {
  emit('change', placement.value[0] as FieldRow, written);
}
</script>

<template>
  <!-- list-order: the action's own field sequence from its descriptor, the order the action reads its inputs -->
  <StepField
    v-for="row in plain"
    :key="`${keyPrefix}:${row.name}`"
    :row="row"
    :context="context"
    :earlier="earlier"
    :variables="variables"
    :event-type="eventType"
    :problem="problemOf(row)"
    @change="edit(row, $event)"
  />
  <PlacementField v-if="placement.length > 0" :key="`${keyPrefix}:placement`" :rows="placement" @change="place" />
  <FoldedSection
    v-if="more.length > 0"
    v-model:open="open"
    name="more"
    :title="$t('dashboard.pipelines.workbench.inspector.more')"
    :summary="summary"
  >
    <div class="@container">
      <div class="grid grid-cols-1 gap-x-4 gap-y-3 @sm:grid-cols-2">
        <!-- list-order: the action's own field sequence from its descriptor, the order the action reads its inputs -->
        <StepField
          v-for="row in more"
          :key="`${keyPrefix}:${row.name}`"
          :row="row"
          :context="context"
          :problem="problemOf(row)"
          @change="edit(row, $event)"
        />
      </div>
    </div>
  </FoldedSection>
</template>
