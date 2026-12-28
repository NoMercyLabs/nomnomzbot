<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One titled group of limits. A limit is a meter; a per-message cap is a plain value, because there is
// nothing to use up. The name of a known limit is a plain word; an unknown one shows the name the bot gave it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import ListSort from '@/components/layout/ListSort.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { useListSortControl } from '@/composables/useListSort';

import type { LimitRow } from '../limitRows';
import { formatAmount } from '../limitUnits';

import LimitMeter from './LimitMeter.vue';
import LimitValue from './LimitValue.vue';

const props = defineProps<{
  group: string;
  title: string;
  description: string;
  rows: readonly LimitRow[];
  perMessage?: boolean;
  showBaseline?: boolean;
}>();

const { locale, t, te } = useI18n();

const sort = useListSortControl<'name' | 'uses'>(`limits-${props.group}`, () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'uses',
    label: t('listSort.keys.uses'),
    newestFirst: true,
  },
]);

function labelOf(row: LimitRow): string {
  const path = `dashboard.settings.resourceLimits.limits.names.${row.key}`;

  return te(path)
    ? t(path)
    : row.label;
}

function capOf(row: LimitRow): string {
  if (row.level === 'excluded')
    return t('dashboard.settings.resourceLimits.meter.excluded');

  return row.level === 'unlimited'
    ? t('dashboard.settings.resourceLimits.limits.noCap')
    : t('dashboard.settings.resourceLimits.limits.charactersPerMessage', {
        count: row.limit,
        shown: formatAmount(row.limit, row.unit, locale.value),
      });
}

function baselineOf(row: LimitRow): string {
  return t('dashboard.settings.resourceLimits.limits.baseline', {
    value: formatAmount(row.baseline, row.unit, locale.value),
  });
}

const sortedRows = computed(() =>
  sort.sorted(props.rows, (row, key) =>
    key === 'name'
      ? labelOf(row)
      : row.percent),
);
</script>

<template>
  <section :data-group="group" class="grid gap-2">
    <div class="flex items-center justify-between gap-2">
      <h3 class="text-sm font-medium">{{ title }}</h3>
      <ListSort v-bind="sort.control.value" :row-count="sortedRows.length" />
    </div>
    <p class="text-sm text-muted-foreground">{{ description }}</p>
    <RowGroup>
      <template v-for="row in sortedRows" :key="row.key">
        <LimitValue v-if="perMessage" :label="labelOf(row)" :value="capOf(row)" />
        <LimitMeter
          v-else
          :label="labelOf(row)"
          :unit="row.unit"
          :used="row.used"
          :limit="row.limit"
          :percent="row.percent"
          :level="row.level"
          :detail="showBaseline ? baselineOf(row) : undefined"
        />
      </template>
    </RowGroup>
  </section>
</template>
