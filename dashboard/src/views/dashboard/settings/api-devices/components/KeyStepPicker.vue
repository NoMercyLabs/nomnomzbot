<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks the steps a key may run, out of every step of the bot. The groups are closed at the start, because the
// list is long; a search opens the groups that hold a match.
import { computed, ref, useTemplateRef, watch } from 'vue';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import LoadingLine from '@/components/layout/LoadingLine.vue';
import SearchField from '@/components/layout/SearchField.vue';
import { merge } from '@/lib/array';
import { searchRank } from '@/views/dashboard/pipelines/components/stepGroups';

import KeyStepGroup from './KeyStepGroup.vue';
import { useKeySteps } from './useKeySteps';

const picks = defineModel<string[]>({ required: true });

const {
  actions,
  groups,
  state,
  error,
  refetch,
} = useKeySteps();
const root = useTemplateRef<HTMLElement>('root');
const search = ref('');
const searching = computed(() => search.value.trim() !== '');

// The groups the person opened, or closed during a search.
const flipped = ref<string[]>([]);

watch(searching, () => {
  flipped.value = [];
});

const shown = computed(() => {
  if (!searching.value)
    return groups.value;

  return groups.value
    .map((group) => {
      const rows = group.rows.filter((row) => searchRank(row, group.heading, search.value) > 0);

      return { ...group, rows };
    })
    .filter((group) => group.rows.length > 0);
});

function setOpen(key: string, open: boolean): void {
  const others = flipped.value.filter((entry) => entry !== key);

  flipped.value = open === searching.value
    ? others
    : [...others, key];
}

function pick(types: string[], on: boolean): void {
  const others = picks.value.filter((type) => !types.includes(type));

  picks.value = on
    ? Array.from(merge(others, types))
    : others;

  // A tick is a button and sends no change event of its own; the dialog around it listens for one to know that
  // it holds unsaved work.
  root.value?.dispatchEvent(new Event('change', { bubbles: true }));
}
</script>

<template>
  <div ref="root" data-step-picker class="grid min-w-0 gap-3">
    <LoadingLine v-if="state === 'loading'">
      {{ $t('dashboard.settings.apiDevices.steps.loading') }}
    </LoadingLine>
    <InlineNotice
      v-else-if="state === 'error'"
      data-steps-failed
      tone="error"
      compact
      :error="error"
      :on-retry="() => void refetch()"
    >
      {{ $t('dashboard.settings.apiDevices.steps.failed') }}
    </InlineNotice>
    <p v-else-if="state === 'empty'" class="m-0 text-sm text-muted-foreground">
      {{ $t('dashboard.settings.apiDevices.steps.empty') }}
    </p>
    <template v-else>
      <!-- Typing in the search changes nothing about the key, and Enter there must not send the form. -->
      <div @input.stop @change.stop @keydown.enter.prevent.stop>
        <SearchField
          v-model="search"
          keyless
          :placeholder="$t('dashboard.settings.apiDevices.steps.search')"
        />
      </div>
      <p data-steps-count role="status" class="m-0 text-sm text-muted-foreground tabular-nums">
        {{ $t('dashboard.settings.apiDevices.steps.count', { count: picks.length, total: actions.length }) }}
      </p>
      <div class="max-h-80 overflow-y-auto overscroll-contain border-y border-border">
        <KeyStepGroup
          v-for="group in shown"
          :key="group.key"
          :group="group"
          :picks="picks"
          :open="flipped.includes(group.key) !== searching"
          @update:open="setOpen(group.key, $event)"
          @pick="pick"
        />
        <p v-if="shown.length === 0" data-steps-no-match class="m-0 py-3 text-sm text-muted-foreground">
          {{ $t('dashboard.settings.apiDevices.steps.noMatch') }}
        </p>
      </div>
    </template>
  </div>
</template>
