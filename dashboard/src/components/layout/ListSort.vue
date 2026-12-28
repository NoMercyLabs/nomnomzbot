<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="T extends string">
// The sort control of a list: one quiet menu in the list's head that shows the open key and its direction. The
// menu holds the keys, then the flip of the direction. It never looks like the view tabs, which change what the
// list holds. With zero or one row there is nothing to sort, so it is not there.
// It pairs with useListSort; the list panel takes it in its actions slot.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import type { SortDirection } from '@/composables/useTableSort';
import type { AcceptableValue } from 'reka-ui';
import IconArrowDown from '~icons/nnz/arrow-down';
import IconArrowUp from '~icons/nnz/arrow-up';
import IconChevronDown from '~icons/nnz/chevron-down';

const props = defineProps<{
  label: string;
  options: readonly { value: T; label: string }[];
  direction: SortDirection;
  // How many rows the list shows now. With one row or none there is nothing to sort, so it hides.
  rowCount: number;
}>();

defineEmits<{ flip: [] }>();

const key = defineModel<T>({ required: true });

const { t } = useI18n();

const openLabel = computed<string>(() =>
  props.options.find((option) => option.value === key.value)?.label ?? '');

// The item names what pressing it does, not what the list is now.
const flipLabel = computed<string>(() =>
  props.direction === 'asc'
    ? t('listSort.toDescending')
    : t('listSort.toAscending'));

// The radio group hands back any value it can hold; only one of the offered keys is taken.
function choose(value: AcceptableValue): void {
  const picked = props.options.find((option) => option.value === value);

  if (picked !== undefined) {
    key.value = picked.value;
  }
}
</script>

<template>
  <DropdownMenu v-if="rowCount > 1">
    <DropdownMenuTrigger as-child>
      <Button
        data-list-sort
        type="button"
        variant="ghost"
        size="sm"
        :aria-label="`${label}: ${openLabel}`"
      >
        <IconArrowUp v-if="direction === 'asc'" aria-hidden="true" />
        <IconArrowDown v-else aria-hidden="true" />
        {{ openLabel }}
        <IconChevronDown aria-hidden="true" />
      </Button>
    </DropdownMenuTrigger>
    <DropdownMenuContent align="end">
      <DropdownMenuLabel>{{ label }}</DropdownMenuLabel>
      <DropdownMenuRadioGroup :model-value="key" @update:model-value="choose">
        <DropdownMenuRadioItem
          v-for="option in options"
          :key="option.value"
          :value="option.value"
          data-list-sort-key
        >
          {{ option.label }}
        </DropdownMenuRadioItem>
      </DropdownMenuRadioGroup>
      <DropdownMenuSeparator />
      <DropdownMenuItem data-list-sort-flip @select="$emit('flip')">
        <IconArrowDown v-if="direction === 'asc'" aria-hidden="true" />
        <IconArrowUp v-else aria-hidden="true" />
        {{ flipLabel }}
      </DropdownMenuItem>
    </DropdownMenuContent>
  </DropdownMenu>
</template>
