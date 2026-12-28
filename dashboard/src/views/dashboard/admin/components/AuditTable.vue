<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One row per audit entry, newest first: when, who, what permission, which tenant and what the answer was.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { AdminAuditEntry } from '@/api/adminAudit';
import DateTime from '@/components/layout/DateTime.vue';
import ListSort from '@/components/layout/ListSort.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Badge } from '@/components/ui/badge';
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

type AuditSort = 'when' | 'principal' | 'permission' | 'outcome';

const props = defineProps<{ rows: readonly AdminAuditEntry[] }>();

const { t } = useI18n();
const sort = useListSortControl<AuditSort>('admin-audit', () => [
  {
    value: 'when',
    label: t('dashboard.admin.audit.columns.when'),
    newestFirst: true,
  },
  { value: 'principal', label: t('dashboard.admin.audit.columns.principal') },
  { value: 'permission', label: t('dashboard.admin.audit.columns.permission') },
  { value: 'outcome', label: t('dashboard.admin.audit.columns.outcome') },
]);

const sortedRows = computed<AdminAuditEntry[]>(() =>
  sort.sorted(props.rows, (row, key) => {
    switch (key) {
      case 'principal':
        return row.principalType;
      case 'permission':
        return row.permission;
      case 'outcome':
        return row.outcome;
      case 'when':
        return Date.parse(row.occurredAt);
    }
  }));
</script>

<template>
  <div class="flex justify-end pb-2">
    <ListSort v-bind="sort.control.value" :row-count="sortedRows.length" />
  </div>
  <Table stacked>
    <TableHeader>
      <TableRow class="hover:bg-transparent">
        <TableHead>{{ $t("dashboard.admin.audit.columns.when") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.audit.columns.principal") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.audit.columns.permission") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.audit.columns.target") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.audit.columns.justification") }}</TableHead>
        <TableHead>{{ $t("dashboard.admin.audit.columns.outcome") }}</TableHead>
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow v-for="row in sortedRows" :key="row.id" data-audit-row>
        <TableCell stack="title" class="whitespace-nowrap tabular-nums max-md:font-medium"><DateTime :value="row.occurredAt" variant="dateTimeFull" /></TableCell>
        <TableCell :label="$t('dashboard.admin.audit.columns.principal')">
          <span class="text-sm">{{ humanize(row.principalType) }}</span>
        </TableCell>
        <TableCell class="font-mono text-xs max-md:text-sm max-md:break-all" :label="$t('dashboard.admin.audit.columns.permission')">{{ row.permission }}</TableCell>
        <TableCell class="text-sm" :label="$t('dashboard.admin.audit.columns.target')">
          <span v-if="row.targetResource" class="break-all">{{ row.targetResource }}</span>
        </TableCell>
        <TableCell class="max-w-64 truncate text-sm max-md:max-w-none max-md:overflow-visible max-md:whitespace-normal" :label="$t('dashboard.admin.audit.columns.justification')">{{ row.justification }}</TableCell>
        <TableCell :label="$t('dashboard.admin.audit.columns.outcome')">
          <div class="flex items-center gap-2">
            <StatusBadge
              data-outcome
              :tone="row.outcome === 'Denied' ? 'bad' : 'ok'"
              :label="$t(`dashboard.admin.audit.outcome.${row.outcome}`)"
            />
            <Badge v-if="row.breakGlass" variant="outline" data-break-glass>
              {{ $t("dashboard.admin.audit.breakGlass") }}
            </Badge>
          </div>
        </TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
