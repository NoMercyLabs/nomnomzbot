<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One kit family: a cell for each state it has, then a line for each state it cannot have, grouped by reason.
// list-order: the states run from rest to busy, the order a control goes through them.
import { computed, type VNode } from 'vue';
import { useI18n } from 'vue-i18n';

import { CONTROL_STATES, type ControlFamily, type ControlState, type LeftOutReason } from './families';

const props = defineProps<{ entry: ControlFamily }>();

defineSlots<{ default: (cell: { state: ControlState }) => VNode[] }>();

const { t } = useI18n();

const shown = computed<ControlState[]>(() =>
  CONTROL_STATES.filter((state) => props.entry.without[state] === undefined));

const leftOut = computed(() => {
  const reasons = new Map<LeftOutReason, ControlState[]>();

  for (const state of CONTROL_STATES) {
    const reason = props.entry.without[state];

    if (reason === undefined) continue;

    reasons.set(reason, [...(reasons.get(reason) ?? []), state]);
  }

  return [...reasons];
});

function stateNames(states: ControlState[]): string {
  const names = states.map((state) => t(`dashboard.catalog.controls.state.${state}`));

  return names.join(', ');
}
</script>

<template>
  <li :data-family="entry.family" class="grid gap-3 py-4 first:pt-0 last:pb-0">
    <h3 class="font-mono text-sm font-semibold">{{ entry.family }}</h3>
    <div class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,11rem),1fr))] items-start gap-4">
      <div v-for="state in shown" :key="state" class="grid min-w-0 gap-2">
        <span class="text-xs text-muted-foreground">
          {{ t(`dashboard.catalog.controls.state.${state}`) }}
        </span>
        <div :data-specimen="state" class="flex min-h-9 min-w-0 flex-wrap items-center">
          <slot :state="state" />
        </div>
      </div>
    </div>
    <ul v-if="leftOut.length > 0" class="grid gap-1 text-xs text-muted-foreground">
      <li v-for="[reason, states] in leftOut" :key="reason" :data-left-out="states.join(' ')">
        {{
          t('dashboard.catalog.controls.leftOut', {
            states: stateNames(states),
            reason: t(`dashboard.catalog.controls.reason.${reason}`),
          })
        }}
      </li>
    </ul>
  </li>
</template>
