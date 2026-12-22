<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Every step a person can add (5-workbench.html:211-235): the checks and groups first, then each catalog
// category with its actions by name. A search on top narrows all of them; a pick adds the step.
import Cross from '~icons/nnz/cross';
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import ListSort from '@/components/layout/ListSort.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { Button } from '@/components/ui/button';
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command';
import { Kbd } from '@/components/ui/kbd';
import { useListSortControl } from '@/composables/useListSort';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { useShortcut } from '@/composables/useShortcut';

import { ADDABLE_BLOCKS, type AddableBlock } from './newSteps';
import { actionGroups, rankedGroups, STEP_SEARCH_KEY } from './stepGroups';
import { blockIcon } from './stepIcons';

const props = withDefaults(defineProps<{
  actions: PipelineActionDescriptor[];
  readOnly: boolean;
  // Where a pick goes, in words, when the person chose a spot; null adds at the end.
  target: string | null;
  // A page that keeps the palette in a closed drawer answers "/" itself, so the key also opens it.
  searchKey?: boolean;
}>(), { searchKey: true });

const emit = defineEmits<{
  block: [kind: AddableBlock];
  action: [type: string];
  release: [];
}>();

const { t, te } = useI18n();
const text = useLocalizedText();
const page = 'dashboard.pipelines.workbench';

// The palette opens A to Z; the flip button reverses the blocks, the categories and the steps in each.
const sort = useListSortControl<'name'>('pipeline-step-palette', () => [
  { value: 'name', label: t('listSort.keys.name') },
]);

const blocks = computed(() =>
  sort.sorted(
    ADDABLE_BLOCKS.map((kind) =>
      ({
        kind,
        title: t(`${page}.block.${kind}`),
        icon: blockIcon(kind),
      })),
    (block) => block.title,
  ));

// What the person typed in the search; the best match of a search comes first.
const search = ref('');

const sortedGroups = computed(() =>
  sort.sorted(
    actionGroups(props.actions, {
      t,
      te,
      text,
    }).map((group) =>
      ({ ...group, rows: sort.sorted(group.rows, (row) => row.title) })),
    (group) => group.heading,
  ));

const groups = computed(() =>
  rankedGroups(sortedGroups.value, search.value));

const root = useTemplateRef<InstanceType<typeof PanelCard>>('root');

// The page opens the palette to add a step; the search takes the keys at once.
function focus(): void {
  root.value?.$el.querySelector('input')?.focus();
}

// A pick empties the search (the list does too), so the next add starts from the whole library.
function pickAction(type: string): void {
  search.value = '';
  emit('action', type);
}

function pickBlock(kind: AddableBlock): void {
  search.value = '';
  emit('block', kind);
}

// The step search is the search of this page, so it answers "/" like every list search.
if (props.searchKey)
  useShortcut(STEP_SEARCH_KEY, focus);

defineExpose({ focus });
</script>

<template>
  <PanelCard
    ref="root"
    data-step-palette
    :title="$t('dashboard.pipelines.workbench.palette.label')"
    class="h-full"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" />
    </template>
    <ReadOnlyScope
      :read-only="readOnly"
      :reason="$t('dashboard.pipelines.noWrite')"
      class="flex h-full min-h-0 flex-col"
    >
      <Command class="min-h-0 flex-1 bg-transparent">
        <CommandInput
          :placeholder="$t('dashboard.pipelines.workbench.palette.find')"
          @update:model-value="search = String($event)"
        >
          <!-- The same quiet key cap as SearchField, curved to this field (8px minus the 4px inset). -->
          <Kbd class="rounded-sm! border border-border bg-transparent">{{ STEP_SEARCH_KEY.key }}</Kbd>
        </CommandInput>
        <p
          v-if="target"
          data-palette-target
          class="mx-2 mt-2 flex items-center gap-2 rounded-md bg-muted py-1 pr-1 pl-3 text-xs font-medium"
        >
          <span class="min-w-0 flex-1">{{ target }}</span>
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            :aria-label="$t('dashboard.pipelines.workbench.palette.release')"
            :title="$t('dashboard.pipelines.workbench.palette.release')"
            @click="$emit('release')"
          >
            <Cross aria-hidden="true" />
          </Button>
        </p>
        <CommandList class="max-h-none min-h-0 flex-1">
          <CommandEmpty>{{ $t('dashboard.pipelines.workbench.palette.noMatch') }}</CommandEmpty>
          <CommandGroup data-palette-group="blocks" :heading="$t('dashboard.pipelines.workbench.palette.blocks')">
            <CommandItem
              v-for="block in blocks"
              :key="block.kind"
              :data-palette-block="block.kind"
              :value="block.title"
              @select="pickBlock(block.kind)"
            >
              <component :is="block.icon" aria-hidden="true" />
              {{ block.title }}
            </CommandItem>
          </CommandGroup>
          <CommandGroup
            v-for="group in groups"
            :key="group.key"
            :data-palette-group="group.key"
            :heading="group.heading"
          >
            <CommandItem
              v-for="row in group.rows"
              :key="row.type"
              :data-palette-action="row.type"
              :value="`${row.title} ${group.heading}`"
              class="items-start"
              @select="pickAction(row.type)"
            >
              <component :is="group.icon" class="mt-0.5" aria-hidden="true" />
              <span class="flex min-w-0 flex-col">
                <span>{{ row.title }}</span>
                <span v-if="row.about" data-palette-about class="line-clamp-2 text-xs text-muted-foreground">
                  {{ row.about }}
                </span>
                <!-- The list search reads the row's text: the category and everyday words find it too. -->
                <span class="hidden"> {{ group.heading }} {{ row.words.join(' ') }}</span>
              </span>
            </CommandItem>
          </CommandGroup>
        </CommandList>
      </Command>
    </ReadOnlyScope>
  </PanelCard>
</template>
