<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Moderation tab of a channel console: the last 50 spam detections, newest first, from the diagnostics
// `moderation` section. Each row says what fired, the trust tier, what happened and why. The message text never
// reaches this page. A dry run or an overturned call reads as a muted note, not as an alarm.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelDiagnostics, type ChannelModeration } from '@/api/adminDiagnostics';
import DateTime from '@/components/layout/DateTime.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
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
import { useSignNames } from '@/views/dashboard/settings/spam-catches/useSignNames';

const props = defineProps<{ channelId: string }>();

const { t } = useI18n();
const signNames = useSignNames();

const diagnostics = useChannelDiagnostics(() => props.channelId, ['moderation']);
const rows = computed<ChannelModeration[]>(() =>
  [...(diagnostics.data.value?.moderation ?? [])].sort(newestFirst((row) => row.detectedAt)));
const state = usePanelState(diagnostics, (data) =>
  (data?.moderation?.length ?? 0) === 0);

function note(row: ChannelModeration): string {
  if (row.overturned)
    return t('dashboard.admin.console.moderation.overturned');

  if (row.wasDryRun)
    return t('dashboard.admin.console.moderation.dryRun', { outcome: humanize(row.wouldHaveBeen ?? '') });

  return DASH;
}
</script>

<template>
  <PanelCard
    data-moderation-tab
    :title="t('dashboard.admin.console.moderation.title')"
    :description="t('dashboard.admin.console.moderation.description')"
    :state="state"
    :error="diagnostics.error.value"
    :empty-text="t('dashboard.admin.console.moderation.empty')"
    :error-text="t('dashboard.admin.console.moderation.error')"
    @retry="diagnostics.refetch()"
  >
    <Table stacked>
      <TableHeader>
        <TableRow class="hover:bg-transparent">
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.time') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.signals') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.tier') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.outcome') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.reason') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.moderation.columns.note') }}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        <TableRow v-for="(row, index) in rows" :key="`${row.detectedAt}-${index}`" data-moderation-row>
          <TableCell stack="title" class="font-medium">
            <DateTime :value="row.detectedAt" variant="dateTime" />
          </TableCell>
          <TableCell class="font-mono text-sm wrap-anywhere" :label="t('dashboard.admin.console.moderation.columns.signals')">
            {{ signNames(row.signals) }}
          </TableCell>
          <TableCell :label="t('dashboard.admin.console.moderation.columns.tier')">
            {{ humanize(row.tier) }}
          </TableCell>
          <TableCell :label="t('dashboard.admin.console.moderation.columns.outcome')">
            {{ t('dashboard.admin.console.moderation.outcomeWith', { outcome: humanize(row.outcome), confidence: row.confidence }) }}
          </TableCell>
          <TableCell
            variant="text"
            class="text-sm"
            :label="t('dashboard.admin.console.moderation.columns.reason')"
          >
            {{ row.reason }}
          </TableCell>
          <TableCell
            variant="text"
            class="text-sm text-muted-foreground"
            :label="t('dashboard.admin.console.moderation.columns.note')"
          >
            {{ note(row) }}
          </TableCell>
        </TableRow>
      </TableBody>
    </Table>
  </PanelCard>
</template>
