<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The support desk: find a person on any tenant, then read their real state, history and the channel's own
// commands and pipelines. Every read carries a reason, which the bot keeps in the audit log, so nothing loads
// until the desk is opened with one. Hosting tenants for third parties is the restricted saas mode, so the page says so.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSupportPeople, useSupportPerson, type SupportPerson } from '@/api/adminSupport';
import { ApiError } from '@/api/errors';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import DetailPane from '@/components/layout/DetailPane.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import type { PanelState } from '@/composables/usePanelState';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';

import ReasonGate from './components/ReasonGate.vue';
import SupportActivityPanels from './components/SupportActivityPanels.vue';
import SupportPersonPanels from './components/SupportPersonPanels.vue';

const { t } = useI18n();

// The reason the desk is open with; empty while it is closed.
const justification = ref('');
const search = ref('');
const typed = refDebounced(search, 300);

const people = useSupportPeople(typed, justification);

// One search answers at most one page of people, so the page sorts what it has.
type SupportSort = 'name' | 'lastSeen' | 'channels';

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<SupportSort>('admin-support', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'lastSeen',
    label: t('listSort.keys.lastSeen'),
    newestFirst: true,
  },
  {
    value: 'channels',
    label: t('dashboard.admin.support.list.mostChannels'),
    newestFirst: true,
  },
]);

function sortValue(row: SupportPerson, key: SupportSort): number | string {
  if (key === 'channels')
    return Number(row.tenantCount);

  if (key === 'lastSeen')
    return row.lastSeenAt
      ? Date.parse(row.lastSeenAt)
      : 0;

  return row.displayName;
}

const rows = computed<SupportPerson[]>(() => sort.sorted(people.data.value?.data ?? [], sortValue));
const ready = computed(() => justification.value.trim() !== '');

const queryState = usePanelState(people, (page) =>
  (page.data?.length ?? 0) === 0);
const listState = computed<PanelState>(() =>
  !ready.value || typed.value.trim() === ''
    ? 'empty'
    : queryState.value,
);

const emptyText = computed<string>(() => {
  if (!ready.value)
    return t('dashboard.admin.support.needReason');

  return typed.value.trim() === ''
    ? t('dashboard.admin.support.list.typeName')
    : t('dashboard.admin.support.list.empty');
});
const emptyTitle = computed<string>(() => {
  if (!ready.value)
    return t('dashboard.admin.support.list.needReasonTitle');

  return typed.value.trim() === ''
    ? t('dashboard.admin.support.list.typeNameTitle')
    : t('dashboard.admin.support.list.emptyTitle');
});
const idleText = computed<string>(() =>
  ready.value
    ? t('dashboard.admin.support.pick')
    : t('dashboard.admin.support.needReason'),
);
const listError = computed<string>(() =>
  people.error.value instanceof ApiError && people.error.value.status === 403
    ? t('dashboard.admin.support.forbidden')
    : t('dashboard.admin.support.list.error'),
);

const pane = useQueryPane('person');
const selectedId = pane.id;
// The same read the panels of the person use, so the name also shows when the search does not list them.
const person = useSupportPerson(selectedId, justification);
const selectedName = computed<string | undefined>(() =>
  rows.value.find((row) => row.userId === selectedId.value)?.displayName ??
  person.data.value?.displayName);

function pick(row: SupportPerson): void {
  pane.open(row.userId);
}

function metaOf(row: SupportPerson): string {
  return t('dashboard.admin.support.list.meta', {
    username: row.username,
    count: Number(row.tenantCount),
  });
}
</script>

<template>
  <PageHeader :title="t('dashboard.admin.support.title')" :crumb="t('dashboard.admin.crumb')">
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ListDetail :show-detail="selectedId !== null">
    <template #list>
      <div class="flex min-h-0 flex-1 flex-col gap-3">
        <ReasonGate
          v-model="justification"
          input-id="support-reason"
          :label="t('dashboard.admin.support.reason')"
        />
        <ListPanel
          v-model="search"
          tier="lead"
          :title="t('dashboard.admin.support.list.title')"
          :placeholder="t('dashboard.admin.support.search')"
          :count="t('dashboard.admin.support.list.count', { count: rows.length })"
          :state="listState"
          :error="people.error.value"
          :searched="ready ? typed : ''"
          :empty-title="emptyTitle"
          :empty-text="emptyText"
          :error-text="listError"
          @retry="people.refetch()"
        >
          <template v-if="!tablet" #actions>
            <ListSort v-bind="sort.control.value" />
          </template>
          <SummaryRow
            v-for="row in rows"
            :key="row.userId"
            data-person-row
            pick
            truncate
            :selected="row.userId === selectedId"
            :title="row.displayName"
            :detail="metaOf(row)"
            @click="pick(row)"
          />
        </ListPanel>
      </div>
    </template>
    <template #detail>
      <DetailEditorPane
        :open="selectedId !== null && ready"
        :idle-title="t('dashboard.admin.support.list.idleTitle')"
        :idle-text="idleText"
        :back-label="t('common.back')"
        @back="pane.close()"
      >
        <DetailPane v-if="selectedId !== null">
          <template #header>
            <h2 class="text-lg font-semibold">{{ selectedName }}</h2>
          </template>
          <SupportPersonPanels :person-id="selectedId" :justification="justification" />
          <SupportActivityPanels :person-id="selectedId" :justification="justification" />
        </DetailPane>
      </DetailEditorPane>
    </template>
  </ListDetail>
  <p data-saas-restricted class="px-6 pb-4 text-sm text-muted-foreground">
    {{ t("dashboard.admin.support.restricted") }}
  </p>
</template>
