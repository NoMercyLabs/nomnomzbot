<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Every pipeline of the channel: a search box and one row per pipeline. A row opens its workbench.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';

import { useChannelAccess } from '@/api/access';
import { usePipelines, type PipelineListItem } from '@/api/pipelines';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { recordSortValue, useListSortControl, type RecordSortKey } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { agoText } from '@/lib/time';

import NewPipelineDialog from './components/NewPipelineDialog.vue';

const { t, locale } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);
const pipelines = usePipelines(channelId);

const canWrite = computed(() => access.can('pipelines:write'));

const search = ref('');

const panel = usePanelState(pipelines, (data: PipelineListItem[]) =>
  data.length === 0);

type PipelineSort = RecordSortKey | 'uses';

const tablet = useScreenFrom('tablet');

const sort = useListSortControl<PipelineSort>('pipelines', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'updated',
    label: t('listSort.keys.updated'),
    newestFirst: true,
  },
  {
    value: 'lastRun',
    label: t('listSort.keys.lastRun'),
    newestFirst: true,
  },
  {
    value: 'uses',
    label: t('listSort.keys.uses'),
    newestFirst: true,
  },
]);

function sortValue(row: PipelineListItem, key: PipelineSort): number | string {
  if (key === 'uses')
    return Number(row.triggerCount);

  return recordSortValue({ ...row, lastRanAt: row.lastTriggeredAt }, key);
}

const rows = computed(() => {
  const needle = search.value.trim().toLowerCase();
  const found = (pipelines.data.value ?? []).filter((row) =>
    `${row.name} ${row.description ?? ''}`.toLowerCase().includes(needle));

  return sort.sorted(found, sortValue);
});

function detailOf(row: PipelineListItem): string {
  const runs = Number(row.triggerCount);
  const ran = t('dashboard.pipelines.list.runs', { count: runs });

  if (!row.lastTriggeredAt)
    return ran;

  return t('dashboard.pipelines.list.ranLast', {
    runs: ran,
    ago: agoText(row.lastTriggeredAt, new Date(), locale.value),
  });
}

function open(id: string | null): void {
  if (id === null) return;

  void router.push({ name: 'dashboard-pipeline', params: { id } });
}

const creating = ref(false);
</script>

<template>
  <PageHeader :title="$t('dashboard.pipelines.title')">
    <template #actions>
      <PageCreateButton
        data-pipelines-new
        :label="$t('dashboard.pipelines.new')"
        :disabled-reason="canWrite ? undefined : $t('common.readOnly')"
        @create="creating = true"
      />
    </template>
    <template v-if="tablet && access.can('pipelines:read')" #bar>
      <!-- Like Commands: the sort leads the bar over the list; on a phone it sits in the list's own head. -->
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <PageBody dense>
    <ListPanel
      v-if="access.can('pipelines:read')"
      v-model="search"
      :title="$t('dashboard.pipelines.list.title')"
      :placeholder="$t('dashboard.pipelines.list.search')"
      :count="$t('dashboard.pipelines.list.count', { count: rows.length })"
      :state="panel"
      :error-text="$t('dashboard.pipelines.list.error')"
      :error="pipelines.error.value"
      @retry="pipelines.refetch()"
    >
      <template v-if="!tablet" #actions>
        <ListSort v-bind="sort.control.value" />
      </template>
      <template #empty>
        <EmptyState kind="none" :description="$t('dashboard.pipelines.list.empty')">
          <template v-if="canWrite" #action>
            <Button type="button" size="sm" variant="outline" @click="creating = true">
              {{ $t("dashboard.pipelines.list.makeFirst") }}
            </Button>
          </template>
        </EmptyState>
      </template>
      <EmptyState
        v-if="rows.length === 0"
        kind="noMatch"
        :description="$t('dashboard.pipelines.list.noMatch')"
      />
      <SummaryRow
        v-for="row in rows"
        v-else
        :key="row.id"
        pick
        chevron
        :title="row.name"
        :detail="row.description || detailOf(row)"
        class="[&_[data-slot=summary-row-text]>span:nth-child(2)>span]:line-clamp-2"
        data-pipeline-row
        :data-pipeline-id="row.id"
        @click="open(row.id)"
      >
        <template #end>
          <span class="flex items-center gap-2">
            <Badge v-if="row.hasPlatformDefault" variant="secondary">
              {{ $t("dashboard.pipelines.list.readyMade") }}
            </Badge>
            <StatusBadge
              v-if="!row.isEnabled"
              tone="off"
              :label="$t('dashboard.pipelines.list.off')"
            />
          </span>
        </template>
      </SummaryRow>
    </ListPanel>
  </PageBody>
  <NewPipelineDialog v-if="canWrite" v-model:open="creating" @created="open" />
</template>
