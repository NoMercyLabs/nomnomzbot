<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The platform admin's EventSub registry: which topics each channel is subscribed to, in what real state,
// and when each was last confirmed. The bot pages the channels; the page only reads.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useAdminEventSubHealth,
  type AdminEventSubTenantHealth,
  type AdminPageParams,
} from '@/api/adminActivity';
import { useAdminSystemStatus } from '@/api/adminSystem';
import { ApiError } from '@/api/errors';
import { usePanelState } from '@/composables/usePanelState';

import AdminCollectionPage from './components/AdminCollectionPage.vue';
import EventSubHealthTable from './components/EventSubHealthTable.vue';

const PAGE_SIZE: number = 25;

const { t } = useI18n();

const page = ref(1);

const params = computed(() =>
  ({ page: page.value, take: PAGE_SIZE }) as const satisfies AdminPageParams);

const health = useAdminEventSubHealth(params);
// The list is paged, so the number of broken channels comes from the snapshot the system page shows.
const status = useAdminSystemStatus();

const rows = computed<AdminEventSubTenantHealth[]>(() => health.data.value?.data ?? []);
const total = computed(() => Number(health.data.value?.total ?? 0));
const pages = computed(() => Math.max(1, Math.ceil(total.value / PAGE_SIZE)));

const panelState = usePanelState(health, (data) =>
  (data.data?.length ?? 0) === 0);
const listError = computed<string>(() =>
  health.error.value instanceof ApiError && health.error.value.status === 403
    ? t('dashboard.admin.eventsubHealth.list.forbidden')
    : t('dashboard.admin.eventsubHealth.list.error'),
);
const broken = computed(() => Number(status.data.value?.system.brokenChannels ?? 0));
const count = computed<string | undefined>(() => {
  if (!health.data.value)
    return undefined;

  return broken.value > 0
    ? t('dashboard.admin.eventsubHealth.brokenCount', { broken: broken.value, total: total.value })
    : t('dashboard.admin.eventsubHealth.count', { count: total.value });
});
</script>

<template>
  <AdminCollectionPage
    :title="$t('dashboard.admin.eventsubHealth.title')"
    :count="count"
    :page="page"
    :pages="pages"
    :state="panelState"
    :error="health.error.value"
    :list-title="$t('dashboard.admin.eventsubHealth.list.title')"
    :description="$t('dashboard.admin.eventsubHealth.list.description')"
    :empty-title="$t('dashboard.admin.eventsubHealth.list.emptyTitle')"
    :empty-text="$t('dashboard.admin.eventsubHealth.list.empty')"
    :error-text="listError"
    @previous="page -= 1"
    @next="page += 1"
    @retry="health.refetch()"
  >
    <EventSubHealthTable :rows="rows" />
  </AdminCollectionPage>
</template>
