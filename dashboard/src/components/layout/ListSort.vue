<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="T extends string">
// The sort control of a list: the keys as one segmented control, whatever their number, then one ghost icon
// button that flips the direction. One look on every list. The button is ghost on purpose: a sort is never the page's main action.
// It pairs with useListSort; the list panel takes it in its actions slot.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import IconAction from '@/components/layout/IconAction.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import type { SortDirection } from '@/composables/useTableSort';
import IconArrowDown from '~icons/nnz/arrow-down';
import IconArrowUp from '~icons/nnz/arrow-up';

const props = defineProps<{
  label: string;
  options: readonly { value: T; label: string }[];
  direction: SortDirection;
}>();

defineEmits<{ flip: [] }>();

const key = defineModel<T>({ required: true });

const { t } = useI18n();

// The button names what pressing it does, not what the list is now.
const flipLabel = computed<string>(() =>
  props.direction === 'asc'
    ? t('listSort.toDescending')
    : t('listSort.toAscending'));
</script>

<template>
  <!-- The keys give up room before the direction button does: on a phone they wrap, the button stays in sight. -->
  <div data-list-sort class="flex max-w-full items-center gap-1">
    <div class="min-w-0">
      <SegmentedControl v-model="key" :label="label" :options="options" />
    </div>
    <IconAction data-list-sort-flip class="shrink-0" :label="flipLabel" @click="$emit('flip')">
      <IconArrowUp v-if="direction === 'asc'" class="size-5" aria-hidden="true" />
      <IconArrowDown v-else class="size-5" aria-hidden="true" />
    </IconAction>
  </div>
</template>
