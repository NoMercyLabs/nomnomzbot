<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The background job queue, newest first. A retry queues a brand-new run of a failed job;
// it is offered only when the bot says so with canRetry (failed, and the pipeline still exists).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useListSortControl } from '@/composables/useListSort';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useTime } from '@/composables/useTime';

import type { AdminScheduledJob } from '@/api/adminActivity';
import ListSort from '@/components/layout/ListSort.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { lookup } from '@/lib/array';
import { humanize } from '@/lib/text';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';

type JobSort = 'due' | 'channel' | 'state';

const props = defineProps<{ rows: readonly AdminScheduledJob[]; retrying: boolean }>();

// The page asks first, and its question names the job, so it gets the whole row.
defineEmits<{ retry: [job: AdminScheduledJob] }>();

const { t } = useI18n();

const sort = useListSortControl<JobSort>('admin-scheduled-jobs', () => [
  {
    value: 'due',
    label: t('dashboard.admin.scheduledJobs.columns.due'),
    newestFirst: true,
  },
  { value: 'channel', label: t('dashboard.admin.scheduledJobs.columns.channel') },
  { value: 'state', label: t('dashboard.admin.scheduledJobs.columns.state') },
]);

const sortedRows = computed<AdminScheduledJob[]>(() =>
  sort.sorted(props.rows, (row, key) => {
    switch (key) {
      case 'channel':
        return row.channelDisplayName;
      case 'state':
        return row.displayState;
      case 'due':
        return Date.parse(row.dueAt);
    }
  }));
const time = useTime();
const { can } = usePlatformCan();

const tones = {
  succeeded: 'ok',
  failed: 'bad',
  running: 'live',
} as const satisfies Record<string, StatusTone>;

function toneOf(state: string): StatusTone {
  return lookup(tones, state) ?? 'off';
}

function stamp(value: string | null | undefined): string {
  return value == null
    ? t('dashboard.admin.scheduledJobs.none')
    : time.dateTime(value);
}
</script>

<template>
  <div class="flex justify-end pb-2">
    <ListSort v-bind="sort.control.value" :row-count="sortedRows.length" />
  </div>
  <Table stacked>
    <TableHeader>
      <TableRow class="hover:bg-transparent">
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.channel") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.pipeline") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.state") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.due") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.fired") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.scheduledJobs.columns.trigger") }}</TableHead>
        <TableHead />
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow v-for="row in sortedRows" :key="row.id" data-job-row>
        <TableCell variant="text" stack="title" class="font-medium">
          {{ row.channelDisplayName }}
        </TableCell>
        <TableCell
          variant="text"
          :class="{ 'text-muted-foreground': !row.pipelineExists }"
          :label="$t('dashboard.admin.scheduledJobs.columns.pipeline')"
        >
          {{ row.pipelineName ?? $t("dashboard.admin.scheduledJobs.pipelineGone") }}
        </TableCell>
        <TableCell :label="$t('dashboard.admin.scheduledJobs.columns.state')">
          <StatusBadge :tone="toneOf(row.displayState)" :label="humanize(row.displayState)" />
        </TableCell>
        <TableCell class="text-muted-foreground" :label="$t('dashboard.admin.scheduledJobs.columns.due')">{{ stamp(row.dueAt) }}</TableCell>
        <TableCell class="text-muted-foreground" :label="$t('dashboard.admin.scheduledJobs.columns.fired')">{{ stamp(row.firedAt) }}</TableCell>
        <TableCell variant="text" :label="$t('dashboard.admin.scheduledJobs.columns.trigger')">
          {{ row.triggeredByDisplayName }}
        </TableCell>
        <TableCell stack="actions" class="text-right">
          <Button
            v-if="row.canRetry && can('iam:manage')"
            variant="outline"
            size="sm"
            :disabled="retrying"
            @click="$emit('retry', row)"
          >
            {{ $t("dashboard.admin.scheduledJobs.retry") }}
          </Button>
        </TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
