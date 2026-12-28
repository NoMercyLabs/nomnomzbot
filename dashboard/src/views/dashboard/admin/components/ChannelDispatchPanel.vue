<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Dispatch tab of a channel console: the last 50 Discord notification dispatches, newest first, from the
// diagnostics `dispatch` section. Only a failed row carries the red badge and the error the platform gave.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelDiagnostics, type ChannelDispatch } from '@/api/adminDiagnostics';
import DateTime from '@/components/layout/DateTime.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { usePanelState } from '@/composables/usePanelState';
import { newestFirst } from '@/lib/order';
import { DASH, humanize } from '@/lib/text';

const props = defineProps<{ channelId: string }>();

const { t } = useI18n();

const diagnostics = useChannelDiagnostics(() => props.channelId, ['dispatch']);
const rows = computed<ChannelDispatch[]>(() =>
  [...(diagnostics.data.value?.dispatch ?? [])].sort(newestFirst((row) => row.dispatchedAt)));
const state = usePanelState(diagnostics, (data) =>
  (data?.dispatch?.length ?? 0) === 0);
</script>

<template>
  <PanelCard
    data-dispatch-tab
    :title="t('dashboard.admin.console.dispatch.title')"
    :description="t('dashboard.admin.console.dispatch.description')"
    :state="state"
    :error="diagnostics.error.value"
    :empty-text="t('dashboard.admin.console.dispatch.empty')"
    :error-text="t('dashboard.admin.console.dispatch.error')"
    @retry="diagnostics.refetch()"
  >
    <Table stacked>
      <TableHeader>
        <TableRow class="hover:bg-transparent">
          <TableHead>{{ t('dashboard.admin.console.dispatch.columns.time') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.dispatch.columns.trigger') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.dispatch.columns.result') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.dispatch.columns.error') }}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        <TableRow v-for="(row, index) in rows" :key="`${row.dispatchedAt}-${index}`" data-dispatch-row>
          <TableCell stack="title" class="font-medium">
            <DateTime :value="row.dispatchedAt" variant="dateTime" />
          </TableCell>
          <TableCell class="font-mono text-sm" :label="t('dashboard.admin.console.dispatch.columns.trigger')">
            {{ humanize(row.triggerType) }}
          </TableCell>
          <TableCell :label="t('dashboard.admin.console.dispatch.columns.result')">
            <StatusBadge
              v-if="row.status === 'failed'"
              tone="bad"
              :label="t('dashboard.admin.console.dispatch.result.failed')"
            />
            <span v-else class="text-sm text-muted-foreground">
              {{ t(`dashboard.admin.console.dispatch.result.${row.status}`, humanize(row.status)) }}
            </span>
          </TableCell>
          <TableCell
            variant="text"
            class="text-sm"
            :label="t('dashboard.admin.console.dispatch.columns.error')"
          >
            {{ row.error ?? DASH }}
          </TableCell>
        </TableRow>
      </TableBody>
    </Table>
  </PanelCard>
</template>
