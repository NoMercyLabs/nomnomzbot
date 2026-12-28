<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Twitch events tab of a channel console: the channel's EventSub subscription rows from the diagnostics
// `eventsub` section, the broken rows first and then by event name. Only a failed or revoked row, or one that
// is switched off, carries a badge.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelDiagnostics, type ChannelEventSub } from '@/api/adminDiagnostics';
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
import { byText } from '@/lib/order';
import { DASH, humanize } from '@/lib/text';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';

const props = defineProps<{ channelId: string }>();

const { t } = useI18n();
const eventName = useEventName();

const diagnostics = useChannelDiagnostics(() => props.channelId, ['eventsub']);
const state = usePanelState(diagnostics, (data) =>
  (data?.eventSub?.length ?? 0) === 0);

const broken = (row: ChannelEventSub): boolean =>
  !row.enabled || row.status === 'failed' || row.status === 'revoked';

const byEventName = byText<ChannelEventSub>((row) => eventName(row.eventType));
const rows = computed<ChannelEventSub[]>(() => {
  const sent = diagnostics.data.value?.eventSub ?? [];

  return [...sent].sort(
    (left, right) => Number(broken(right)) - Number(broken(left)) || byEventName(left, right),
  );
});

function stateLabel(row: ChannelEventSub): string {
  const key = row.enabled
    ? row.status
    : 'off';

  return t(`dashboard.admin.console.eventsub.state.${key}`, humanize(key));
}
</script>

<template>
  <PanelCard
    data-eventsub-tab
    :title="t('dashboard.admin.console.eventsub.title')"
    :description="t('dashboard.admin.console.eventsub.description')"
    :state="state"
    :error="diagnostics.error.value"
    :empty-text="t('dashboard.admin.console.eventsub.empty')"
    :error-text="t('dashboard.admin.console.eventsub.error')"
    @retry="diagnostics.refetch()"
  >
    <Table stacked>
      <TableHeader>
        <TableRow class="hover:bg-transparent">
          <TableHead>{{ t('dashboard.admin.console.eventsub.columns.event') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.eventsub.columns.state') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.eventsub.columns.transport') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.eventsub.columns.error') }}</TableHead>
          <TableHead>{{ t('dashboard.admin.console.eventsub.columns.updated') }}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        <TableRow v-for="row in rows" :key="row.id" data-eventsub-row>
          <TableCell stack="title" class="font-mono text-sm font-medium wrap-anywhere">
            {{ eventName(row.eventType) }}
          </TableCell>
          <TableCell :label="t('dashboard.admin.console.eventsub.columns.state')">
            <StatusBadge v-if="broken(row)" tone="bad" :label="stateLabel(row)" />
            <span v-else class="text-sm text-muted-foreground">{{ stateLabel(row) }}</span>
          </TableCell>
          <TableCell class="text-sm" :label="t('dashboard.admin.console.eventsub.columns.transport')">
            {{ row.transport }}
          </TableCell>
          <TableCell
            variant="text"
            class="text-sm"
            :label="t('dashboard.admin.console.eventsub.columns.error')"
          >
            {{ row.lastError ?? DASH }}
          </TableCell>
          <TableCell class="text-sm" :label="t('dashboard.admin.console.eventsub.columns.updated')">
            <DateTime :value="row.updatedAt" variant="dateTime" />
          </TableCell>
        </TableRow>
      </TableBody>
    </Table>
  </PanelCard>
</template>
