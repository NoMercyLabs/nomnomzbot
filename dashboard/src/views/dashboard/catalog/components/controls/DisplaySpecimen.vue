<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The parts that show something. The chart stands in ChartPanel, the one way the dashboard draws one.
// list-order: the two demo days of the chart and the table run in time.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import ChartPanel, { type ChartSeries } from '@/components/layout/ChartPanel.vue';
import { Avatar, AvatarFallback } from '@/components/ui/avatar';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Empty, EmptyDescription, EmptyHeader, EmptyTitle } from '@/components/ui/empty';
import { Item, ItemContent, ItemTitle } from '@/components/ui/item';
import { Kbd, KbdGroup } from '@/components/ui/kbd';
import { Separator } from '@/components/ui/separator';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';

import { lookOf, type ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
const look = computed(() => lookOf(props.state));

// Sample marks that read the same in every language: initials and key caps.
const initials = 'NN';
const caps = ['Ctrl', 'K'];

const days = [
  { day: new Date('2026-01-01T00:00:00Z'), lines: 12 },
  { day: new Date('2026-01-02T00:00:00Z'), lines: 34 },
];

const series: ChartSeries[] = [
  {
    key: 'lines',
    labelKey: 'dashboard.catalog.controls.demo.label',
    color: 'chart-1',
  },
];

const chartState = computed(() => {
  switch (props.state) {
    case 'busy':
      return 'loading';
    case 'error':
      return 'error';
    default:
      return 'ready';
  }
});
</script>

<template>
  <Avatar v-if="family === 'avatar'">
    <AvatarFallback>{{ initials }}</AvatarFallback>
  </Avatar>
  <Badge
    v-else-if="family === 'badge'"
    :as="state === 'focus' ? 'button' : 'span'"
    :data-focus-shown="look['data-focus-shown']"
  >
    {{ t('dashboard.catalog.controls.demo.label') }}
  </Badge>
  <Card v-else-if="family === 'card'" class="w-full">
    <CardHeader>
      <CardTitle>{{ t('dashboard.catalog.controls.demo.title') }}</CardTitle>
    </CardHeader>
    <CardContent>{{ t('dashboard.catalog.controls.demo.text') }}</CardContent>
  </Card>
  <ChartPanel
    v-else-if="family === 'chart'"
    class="w-full"
    kind="bar"
    x="day"
    :title="t('dashboard.catalog.controls.demo.title')"
    :takeaway="t('dashboard.catalog.controls.demo.text')"
    :data="days"
    :series="series"
    :state="chartState"
  />
  <Empty v-else-if="family === 'empty'">
    <EmptyHeader>
      <EmptyTitle>{{ t('dashboard.catalog.controls.demo.title') }}</EmptyTitle>
      <EmptyDescription>{{ t('dashboard.catalog.controls.demo.text') }}</EmptyDescription>
    </EmptyHeader>
  </Empty>
  <Item
    v-else-if="family === 'item'"
    variant="outline"
    :as="state === 'focus' ? 'button' : 'div'"
    :data-focus-shown="look['data-focus-shown']"
  >
    <ItemContent>
      <ItemTitle>{{ t('dashboard.catalog.controls.demo.title') }}</ItemTitle>
    </ItemContent>
  </Item>
  <KbdGroup v-else-if="family === 'kbd'">
    <Kbd v-for="cap in caps" :key="cap">{{ cap }}</Kbd>
  </KbdGroup>
  <div v-else-if="family === 'separator'" class="grid w-full gap-2 text-sm">
    <span>{{ t('dashboard.catalog.controls.demo.first') }}</span>
    <Separator />
    <span>{{ t('dashboard.catalog.controls.demo.second') }}</span>
  </div>
  <Table v-else-if="family === 'table'">
    <TableHeader>
      <TableRow>
        <TableHead>{{ t('dashboard.catalog.controls.demo.label') }}</TableHead>
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow>
        <TableCell>{{ t('dashboard.catalog.controls.demo.value') }}</TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
