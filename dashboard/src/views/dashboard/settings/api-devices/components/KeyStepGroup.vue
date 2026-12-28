<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One group of steps: a tick for the group and one per step. The tick and the count in the head are about the
// steps the group shows, so during a search the tick never picks a step that is not on screen.
// list-sort-exempt: ticks of a form, not a list to browse; stepGroups.ts sorts the groups and their steps by name.
import { computed, useId } from 'vue';
import Check from '~icons/nnz/check';
import ChevronDown from '~icons/nnz/chevron-down';
import Subtract from '~icons/nnz/subtract';

import { Checkbox } from '@/components/ui/checkbox';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import type { ActionGroup } from '@/views/dashboard/pipelines/components/stepGroups';

const props = defineProps<{ group: ActionGroup; picks: readonly string[] }>();
const emit = defineEmits<{ pick: [types: string[], on: boolean] }>();
const open = defineModel<boolean>('open', { required: true });

const aboutId = useId();
const types = computed(() => props.group.rows.map((row) => row.type));
const picked = computed(() => types.value.filter((type) => props.picks.includes(type)).length);

const ticked = computed<boolean | 'indeterminate'>(() => {
  if (picked.value === 0)
    return false;

  return picked.value === types.value.length || 'indeterminate';
});
</script>

<template>
  <Collapsible
    v-model:open="open"
    :data-step-group="group.key"
    class="border-t border-border first:border-t-0"
  >
    <div class="flex items-center gap-3 px-1">
      <Checkbox
        data-group-tick
        :model-value="ticked"
        :aria-label="$t('dashboard.settings.apiDevices.steps.wholeGroup', { group: group.heading })"
        @update:model-value="emit('pick', types, $event === true)"
      >
        <component :is="ticked === 'indeterminate' ? Subtract : Check" />
      </Checkbox>
      <CollapsibleTrigger
        type="button"
        class="group flex min-h-10 min-w-0 flex-1 items-center gap-2 text-left text-sm"
      >
        <component :is="group.icon" class="size-5 flex-none" aria-hidden="true" />
        <span class="min-w-0 flex-1 font-medium">{{ group.heading }}</span>
        <span data-group-count class="text-muted-foreground tabular-nums">
          {{ $t('dashboard.settings.apiDevices.steps.groupCount', { picked, total: types.length }) }}
        </span>
        <ChevronDown
          class="size-4 flex-none text-muted-foreground transition-transform
            group-data-[state=open]:rotate-180"
          aria-hidden="true"
        />
      </CollapsibleTrigger>
    </div>
    <CollapsibleContent>
      <ul class="m-0 grid list-none gap-1 p-0 pb-3 pl-8">
        <li v-for="row in group.rows" :key="row.type">
          <label class="flex items-start gap-3 py-1.5 text-sm">
            <Checkbox
              class="mt-0.5"
              :data-step="row.type"
              :model-value="picks.includes(row.type)"
              :aria-label="row.title"
              :aria-describedby="row.about ? `${aboutId}-${row.type}` : undefined"
              @update:model-value="emit('pick', [row.type], $event === true)"
            />
            <span class="min-w-0">
              {{ row.title }}
              <span
                v-if="row.about"
                :id="`${aboutId}-${row.type}`"
                class="block text-pretty text-muted-foreground"
              >{{ row.about }}</span>
            </span>
          </label>
        </li>
      </ul>
    </CollapsibleContent>
  </Collapsible>
</template>
