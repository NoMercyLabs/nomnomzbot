<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// Data requests: the platform ledger of export, erasure and opt-out requests, newest first, with the
// counts by status on the status filter. An operator retries a failed erasure after the counted blast radius is shown.
// A subject shows as a hash, never by name. A change arrives over the admin hub.
// It does not use AdminCollectionPage: the ledger loads as one list with no pages and no search, filtered by one
// status select above one lead PanelCard, while AdminCollectionPage is built around a page count and a pager.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  allRequests,
  useErasurePreview,
  useErasureRequests,
  useErasureSummary,
  useRetryErasure,
  type ErasureRequest,
} from '@/api/adminDataRequests';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useTime } from '@/composables/useTime';
import { claimError } from '@/lib/errors';
import { humanize } from '@/lib/text';

const statuses = ['running', 'completed', 'failed'] as const;
const statusLabelKey = (key: string) =>
  `dashboard.admin.dataRequests.status.${key}`;
const types = ['erasure', 'export', 'opt_out'] as const;

const { t, te } = useI18n();
const time = useTime();
const { can } = usePlatformCan();

const savedStatus = useLocalStorage<string>('nnz.adminDataRequests.status', allRequests);
// A browser can still hold a status the filter no longer offers. That one shows every request.
const status = computed<string>({
  get: () =>
    statuses.find((known) => known === savedStatus.value) ?? allRequests,
  set: (chosen) => {
    savedStatus.value = chosen;
  },
});
const requestType = useLocalStorage<string>('nnz.adminDataRequests.type', allRequests);
const retrying = ref<ErasureRequest | null>(null);
const failure = ref<string | null>(null);

const filter = computed(() => ({
  status: status.value,
  requestType: requestType.value,
}));

const requests = useErasureRequests(filter);
const summary = useErasureSummary();
const preview = useErasurePreview(retrying);
const retry = useRetryErasure();

const listState = usePanelState(requests, (rows) =>
  rows.length === 0);
const filtered = computed(() =>
  status.value !== allRequests || requestType.value !== allRequests);

function clearFilters(): void {
  status.value = allRequests;
  requestType.value = allRequests;
}

type RequestSort = 'requested' | 'type' | 'rows';

const sort = useListSortControl<RequestSort>('admin-data-requests', () => [
  {
    value: 'requested',
    label: t('dashboard.admin.dataRequests.sort.requested'),
    newestFirst: true,
  },
  { value: 'type', label: t('dashboard.admin.dataRequests.filters.type') },
  {
    value: 'rows',
    label: t('dashboard.admin.dataRequests.sort.rows'),
    newestFirst: true,
  },
]);

const sortedRequests = computed<ErasureRequest[]>(() =>
  sort.sorted(requests.data.value ?? [], (row, key) => {
    switch (key) {
      case 'type':
        return row.requestType;
      case 'rows':
        return Number(row.rowsAffected);
      case 'requested':
        return Date.parse(row.requestedAt);
    }
  }));

const statusOptions = computed(() => {
  const data = summary.data.value;
  const counted = (label: string, count: string | number | undefined): string =>
    count === undefined
      ? label
      : t('dashboard.admin.dataRequests.filters.statusOption', { label, count });

  return [
    {
      key: 'all',
      label: counted(t('dashboard.admin.dataRequests.status.all'), data?.total),
    },
    ...statuses.map((key) => {
      const label = t(statusLabelKey(key));

      return {
        key,
        label: counted(label, data?.[key]),
      };
    }),
  ];
});

// The erasure waits for the count of what it takes away; an old count from the cache does not open it.
const countReady = computed<boolean>(
  () => !preview.isFetching.value && !preview.isError.value && !!preview.data.value,
);
const countFailed = computed<boolean>(() => !preview.isFetching.value && !countReady.value);

const consequence = computed<string | undefined>(() => {
  const counted = preview.data.value;

  if (countFailed.value)
    return undefined;

  if (!countReady.value || !counted)
    return t('dashboard.admin.dataRequests.retry.loading');

  if (counted.categories.length === 0)
    return t('dashboard.admin.dataRequests.retry.nothing');

  return t('dashboard.admin.dataRequests.retry.consequence', {
    rows: counted.totalRows,
    categories: counted.categories.length,
  });
});

const error = computed<string | undefined>(() => failure.value ?? undefined);

function hashOf(row: ErasureRequest): string {
  return row.subjectIdHash.slice(0, 12);
}

function requesterOf(row: ErasureRequest): string {
  const key = `dashboard.admin.dataRequests.requestedBy.${row.requestedBy}`;

  return t('dashboard.admin.dataRequests.list.by', {
    by: te(key)
      ? t(key)
      : humanize(row.requestedBy),
  });
}

function rowsOf(row: ErasureRequest): string {
  const key = `dashboard.admin.dataRequests.list.rows.${row.requestType}`;

  return t(
    te(key)
      ? key
      : 'dashboard.admin.dataRequests.list.rows.opt_out',
    { count: row.rowsAffected },
  );
}

function when(value: string): string {
  return time.dateTime(value);
}

function openRetry(row: ErasureRequest): void {
  failure.value = null;
  retrying.value = row;
}

function close(): void {
  retrying.value = null;
}

async function submit(): Promise<void> {
  const row = retrying.value;

  if (row === null || !countReady.value) return;

  try {
    await retry.mutateAsync(row.id);
    retrying.value = null;
  } catch (error: unknown) {
    claimError(error);
    failure.value = t('dashboard.admin.dataRequests.failed');
  }
}
</script>

<template>
  <PageHeader :title="$t('dashboard.admin.dataRequests.title')" :crumb="$t('dashboard.admin.crumb')" />
  <PageBody dense data-page-body>
    <div data-page-inset class="flex flex-wrap items-center gap-2">
      <Select v-model="status">
        <SelectTrigger
          data-status-filter
          :aria-label="$t('dashboard.admin.dataRequests.filters.status')"
          class="w-48"
        >
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="option in statusOptions" :key="option.key" :value="option.key">
            {{ option.label }}
          </SelectItem>
        </SelectContent>
      </Select>
      <Select v-model="requestType">
        <SelectTrigger
          data-type-filter
          :aria-label="$t('dashboard.admin.dataRequests.filters.type')"
          class="w-40"
        >
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{{ $t("dashboard.admin.dataRequests.type.all") }}</SelectItem>
          <SelectItem v-for="key in types" :key="key" :value="key">
            {{ $t(`dashboard.admin.dataRequests.type.${key}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </div>

    <PanelCard
      tier="lead"
      class="min-h-80 min-w-0 flex-1"
      :title="$t('dashboard.admin.dataRequests.list.title')"
      :description="$t('dashboard.admin.dataRequests.list.description')"
      :state="listState"
      :error="requests.error.value"
      :empty-text="$t('dashboard.admin.dataRequests.list.empty')"
      :empty-kind="filtered ? 'filtered' : 'none'"
      can-clear-filters
      @clear-filters="clearFilters"
      :error-text="$t('dashboard.admin.dataRequests.list.error')"
      @retry="requests.refetch()"
    >
      <template #actions>
        <ListSort v-bind="sort.control.value" :row-count="sortedRequests.length" />
      </template>
      <RowGroup>
        <SummaryRow
          v-for="row in sortedRequests"
          :key="row.id"
          data-request-row
          :title="$t(`dashboard.admin.dataRequests.type.${row.requestType}`)"
        >
          <template #title>
            <span class="flex flex-wrap gap-x-3">
              <span>{{ $t(`dashboard.admin.dataRequests.type.${row.requestType}`) }}</span>
              <span>{{
                $t("dashboard.admin.dataRequests.list.subject", { hash: hashOf(row) })
              }}</span>
            </span>
          </template>
          <template #meta>
            <span class="flex flex-wrap gap-x-3">
              <span>{{ requesterOf(row) }}</span>
              <span>{{ rowsOf(row) }}</span>
              <span>{{
                $t("dashboard.admin.dataRequests.list.requested", { when: when(row.requestedAt) })
              }}</span>
            </span>
            <span v-if="row.failureReason" class="block text-destructive">{{
              row.failureReason
            }}</span>
          </template>
          <template #end>
            <StatusBadge
              :tone="row.status === 'failed' ? 'bad' : 'off'"
              :label="$t(statusLabelKey(row.status))"
            />
          </template>
          <template
            v-if="row.status === 'failed' && row.requestType === 'erasure' && can('compliance:erasure')"
            #trailing
          >
            <Button
              variant="outline"
              data-retry
              @click="openRetry(row)"
            >{{ $t("dashboard.admin.dataRequests.retry.action") }}</Button>
          </template>
        </SummaryRow>
      </RowGroup>
    </PanelCard>

    <FormDialog
      :open="retrying !== null"
      :title="$t('dashboard.admin.dataRequests.retry.title', { hash: retrying ? hashOf(retrying) : '' })"
      :description="consequence"
      :action="$t('dashboard.admin.dataRequests.retry.confirm')"
      :pending="retry.isPending.value"
      :disabled="countFailed"
      :disabled-reason="countReady || countFailed ? undefined : $t('common.off.waitForData')"
      :error="error"
      destructive
      @update:open="close"
      @submit="submit"
    >
      <InlineNotice
        v-if="countFailed"
        data-count-failed
        tone="error"
        :error="preview.error.value"
        :on-retry="() => preview.refetch()"
      >
        {{ $t('dashboard.admin.dataRequests.retry.error') }}
      </InlineNotice>
    </FormDialog>
  </PageBody>
</template>
