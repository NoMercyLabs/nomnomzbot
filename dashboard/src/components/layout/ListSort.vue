<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="T extends string">
// The sort control of a list: the keys as a segmented control (2 or 3 keys) or a select (more), then one ghost
// icon button that flips the direction. The button is ghost on purpose: a sort is never the page's main action.
// It pairs with useListSort; the list panel takes it in its actions slot.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import IconAction from '@/components/layout/IconAction.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import type { SortDirection } from '@/composables/useTableSort';
import IconArrowDown from '~icons/nnz/arrow-down';
import IconArrowUp from '~icons/nnz/arrow-up';

const SEGMENT_LIMIT = 3;

const props = defineProps<{
  label: string;
  options: readonly { value: T; label: string }[];
  direction: SortDirection;
}>();

defineEmits<{ flip: [] }>();

const key = defineModel<T>({ required: true });

const { t } = useI18n();

const segmented = computed<boolean>(() => props.options.length <= SEGMENT_LIMIT);
// The button names what pressing it does, not what the list is now.
const flipLabel = computed<string>(() =>
  props.direction === 'asc'
    ? t('listSort.toDescending')
    : t('listSort.toAscending'));

function choose(next: string): void {
  const chosen = props.options.find((option): boolean => option.value === next);

  if (chosen !== undefined) {
    key.value = chosen.value;
  }
}
</script>

<template>
  <div data-list-sort class="flex items-center gap-1">
    <SegmentedControl v-if="segmented" v-model="key" :label="label" :options="options" />
    <Select v-else :model-value="key" @update:model-value="choose(String($event))">
      <SelectTrigger size="sm" data-list-sort-select :aria-label="label">
        <SelectValue />
      </SelectTrigger>
      <SelectContent position="popper">
        <SelectGroup>
          <SelectItem v-for="option in options" :key="option.value" :value="option.value">
            {{ option.label }}
          </SelectItem>
        </SelectGroup>
      </SelectContent>
    </Select>
    <IconAction data-list-sort-flip :label="flipLabel" @click="$emit('flip')">
      <IconArrowUp v-if="direction === 'asc'" class="size-5" aria-hidden="true" />
      <IconArrowDown v-else class="size-5" aria-hidden="true" />
    </IconAction>
  </div>
</template>
