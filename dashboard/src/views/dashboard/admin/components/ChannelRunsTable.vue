<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The runs of one channel, newest first. A row opens the run's detail; the time is the button, so the keyboard
// reaches it, and the whole row answers a click. A pipeline or person that no longer exists shows as "none".
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChannelRun } from '@/api/adminDiagnostics';
import DateTime from '@/components/layout/DateTime.vue';
import ListSort from '@/components/layout/ListSort.vue';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useListSortControl } from '@/composables/useListSort';
import { humanize } from '@/lib/text';
import { durationText } from '@/lib/time';

import RunFailureKind from './RunFailureKind.vue';
import RunStatus from './RunStatus.vue';

type RunSort = 'time' | 'status' | 'duration';

const props = defineProps<{ rows: readonly ChannelRun[] }>();

defineEmits<{ open: [run: ChannelRun] }>();

const { locale, t } = useI18n();

const sort = useListSortControl<RunSort>('admin-channel-runs', () => [
  {
    value: 'time',
    label: t('dashboard.admin.console.runs.columns.time'),
    newestFirst: true,
  },
  { value: 'status', label: t('dashboard.admin.console.runs.columns.status') },
  {
    value: 'duration',
    label: t('dashboard.admin.console.runs.columns.duration'),
    newestFirst: true,
  },
]);

const sortedRows = computed<ChannelRun[]>(() =>
  sort.sorted(props.rows, (row, key) => {
    switch (key) {
      case 'status':
        return row.status;
      case 'duration':
        return Number(row.durationMs);
      case 'time':
        return Date.parse(row.startedAt);
    }
  }));
</script>

<template>
  <div class="flex justify-end pb-2">
    <ListSort v-bind="sort.control.value" />
  </div>
  <Table stacked>
    <TableHeader>
      <TableRow class="hover:bg-transparent">
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.time') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.trigger') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.pipeline') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.person') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.status') }}</TableHead>
        <TableHead class="text-right">{{ $t('dashboard.admin.console.runs.columns.duration') }}</TableHead>
        <TableHead class="text-right">{{ $t('dashboard.admin.console.runs.columns.hostCalls') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.failure') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.console.runs.columns.error') }}</TableHead>
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow
        v-for="row in sortedRows"
        :key="String(row.id)"
        data-run-row
        class="cursor-pointer"
        @click="$emit('open', row)"
      >
        <TableCell stack="title" class="font-medium">
          <button type="button" class="text-left underline-offset-4 hover:underline">
            <DateTime :value="row.startedAt" variant="dateTime" />
          </button>
        </TableCell>
        <TableCell :label="$t('dashboard.admin.console.runs.columns.trigger')">{{ humanize(row.triggerKind) }}</TableCell>
        <TableCell class="wrap-anywhere" :label="$t('dashboard.admin.console.runs.columns.pipeline')">
          {{ row.pipelineName ?? $t('dashboard.admin.console.runs.none') }}
        </TableCell>
        <TableCell class="wrap-anywhere" :label="$t('dashboard.admin.console.runs.columns.person')">
          {{ row.triggeredByName ?? $t('dashboard.admin.console.runs.none') }}
        </TableCell>
        <TableCell :label="$t('dashboard.admin.console.runs.columns.status')">
          <RunStatus :status="row.status" />
        </TableCell>
        <TableCell class="text-right tabular-nums" :label="$t('dashboard.admin.console.runs.columns.duration')">
          {{ durationText(Number(row.durationMs), locale) }}
        </TableCell>
        <TableCell class="text-right tabular-nums" :label="$t('dashboard.admin.console.runs.columns.hostCalls')">
          {{ Number(row.hostCallCount) }}
        </TableCell>
        <TableCell :label="$t('dashboard.admin.console.runs.columns.failure')">
          <RunFailureKind :kind="row.failureKind" />
        </TableCell>
        <TableCell class="max-w-xs text-muted-foreground wrap-anywhere" :label="$t('dashboard.admin.console.runs.columns.error')">
          {{ row.errorMessage }}
        </TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
