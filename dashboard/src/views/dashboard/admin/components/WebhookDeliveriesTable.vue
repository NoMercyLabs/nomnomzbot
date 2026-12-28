<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Every outbound webhook attempt, newest first. A replay sends a new attempt with the original body;
// it is offered only while the endpoint still exists and is enabled (the bot says so with endpointCanReplay).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useListSortControl } from '@/composables/useListSort';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { humanize } from '@/lib/text';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';

import type { AdminWebhookDelivery } from '@/api/adminActivity';
import DateTime from '@/components/layout/DateTime.vue';
import ListSort from '@/components/layout/ListSort.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';

type DeliverySort = 'sent' | 'endpoint' | 'status' | 'attempt';

const props = defineProps<{ rows: readonly AdminWebhookDelivery[]; replaying: boolean }>();

// The page asks first, and its question names the delivery, so it gets the whole row.
defineEmits<{ replay: [delivery: AdminWebhookDelivery] }>();

const { t } = useI18n();
const eventName = useEventName();
const { can } = usePlatformCan();

const sort = useListSortControl<DeliverySort>('admin-webhook-deliveries', () => [
  {
    value: 'sent',
    label: t('dashboard.admin.webhookDeliveries.columns.sent'),
    newestFirst: true,
  },
  { value: 'endpoint', label: t('dashboard.admin.webhookDeliveries.columns.endpoint') },
  { value: 'status', label: t('dashboard.admin.webhookDeliveries.columns.status') },
  {
    value: 'attempt',
    label: t('dashboard.admin.webhookDeliveries.columns.attempt'),
    newestFirst: true,
  },
]);

const sortedRows = computed<AdminWebhookDelivery[]>(() =>
  sort.sorted(props.rows, (row, key) => {
    switch (key) {
      case 'endpoint':
        return row.endpointName;
      case 'status':
        return row.status;
      case 'attempt':
        return Number(row.attempt);
      case 'sent':
        return Date.parse(row.createdAt);
    }
  }));

function duration(value: AdminWebhookDelivery['durationMs']): string {
  return value == null
    ? t('dashboard.admin.webhookDeliveries.none')
    : t('dashboard.admin.webhookDeliveries.ms', { ms: Number(value) });
}

</script>

<template>
  <div class="flex justify-end pb-2">
    <ListSort v-bind="sort.control.value" :row-count="sortedRows.length" />
  </div>
  <Table stacked>
    <TableHeader>
      <TableRow class="hover:bg-transparent">
        <TableHead>{{ $t('dashboard.admin.webhookDeliveries.columns.endpoint') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.webhookDeliveries.columns.event') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.webhookDeliveries.columns.status') }}</TableHead>
        <TableHead class="text-right">{{ $t('dashboard.admin.webhookDeliveries.columns.code') }}</TableHead>
        <TableHead class="text-right">{{ $t('dashboard.admin.webhookDeliveries.columns.duration') }}</TableHead>
        <TableHead class="text-right">{{ $t('dashboard.admin.webhookDeliveries.columns.attempt') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.webhookDeliveries.columns.sent') }}</TableHead>
        <TableHead>{{ $t('dashboard.admin.webhookDeliveries.columns.error') }}</TableHead>
        <TableHead />
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow v-for="row in sortedRows" :key="String(row.id)" data-delivery-row>
        <TableCell variant="text" stack="title" class="font-medium">
          {{ row.endpointName }}
        </TableCell>
        <TableCell class="font-mono text-sm" :label="$t('dashboard.admin.webhookDeliveries.columns.event')">{{ eventName(row.eventType) }}</TableCell>
        <TableCell :label="$t('dashboard.admin.webhookDeliveries.columns.status')">
          <StatusBadge
            :tone="row.status === 'succeeded'
              ? 'ok'
              : 'bad'"
            :label="humanize(row.status)"
          />
        </TableCell>
        <TableCell class="text-right tabular-nums" :label="$t('dashboard.admin.webhookDeliveries.columns.code')">{{ row.responseCode ?? $t('dashboard.admin.webhookDeliveries.none') }}</TableCell>
        <TableCell class="text-right tabular-nums" :label="$t('dashboard.admin.webhookDeliveries.columns.duration')">
          {{ duration(row.durationMs) }}
        </TableCell>
        <TableCell class="text-right tabular-nums" :label="$t('dashboard.admin.webhookDeliveries.columns.attempt')">{{ row.attempt }}</TableCell>
        <TableCell class="text-muted-foreground" :label="$t('dashboard.admin.webhookDeliveries.columns.sent')"><DateTime :value="row.createdAt" variant="dateTime" /></TableCell>
        <TableCell
          variant="text"
          class="text-muted-foreground"
          :label="$t('dashboard.admin.webhookDeliveries.columns.error')"
        >
          {{ row.error ?? $t('dashboard.admin.webhookDeliveries.none') }}
        </TableCell>
        <TableCell stack="actions" class="text-right">
          <Button
            v-if="row.endpointCanReplay && can('iam:manage')"
            variant="outline"
            size="sm"
            :disabled="replaying"
            @click="$emit('replay', row)"
          >
            {{ $t('dashboard.admin.webhookDeliveries.replay') }}
          </Button>
        </TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
