<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Facts as a label and a value (C11): a value with no source shows a dash and, when given, the reason.
// The value slot lets a row show a StatusBadge or a link instead of plain text.
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import { DASH } from '@/lib/text';

// subgrid: the list takes its columns from the parent grid, so stacked lists share one label column.
defineProps<{ items: readonly KeyValueItem[]; subgrid?: boolean }>();
</script>

<template>
  <dl
    data-slot="key-value-list"
    class="grid gap-x-4 gap-y-2 text-sm"
    :class="subgrid
      ? 'col-span-full grid-cols-subgrid'
      : 'grid-cols-[minmax(6rem,max-content)_minmax(0,1fr)]'"
  >
    <template v-for="item in items" :key="item.label">
      <dt class="text-muted-foreground">{{ item.label }}</dt>
      <dd class="m-0 min-w-0 wrap-anywhere text-balance">
        <slot name="value" :item="item">
          <template v-if="item.value === undefined || item.value === null || item.value === ''">
            {{ DASH }}
            <span v-if="item.reason" class="text-muted-foreground">{{ item.reason }}</span>
          </template>
          <template v-else>{{ item.value }}</template>
        </slot>
      </dd>
    </template>
  </dl>
</template>
