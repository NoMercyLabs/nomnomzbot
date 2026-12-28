<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The platform admin's tenant list: every person who joined, a streamer (full onboarding, owns a channel) or a
// viewer who signed in to link their platforms. A user and their channel are one row, never two lists. The bot
// pages and sorts (newest first); a filter or a search always goes back to page 1. A streamer's row opens the
// channel console; a viewer's row opens the detail beside the list (?user=). ?search= starts the search, so a
// copied link reopens the same list.
import { refDebounced, useLocalStorage } from '@vueuse/core';
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';

import { useAdminTenants, type AdminTenant, type AdminTenantsParams } from '@/api/admin';
import { ApiError } from '@/api/errors';
import FilterBar from '@/components/layout/FilterBar.vue';
import type { FilterOption } from '@/components/layout/filterOption';
import SidePanel from '@/components/layout/SidePanel.vue';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { useWheelSideways } from '@/composables/useWheelSideways';

import AdminCollectionPage from './components/AdminCollectionPage.vue';
import SupportContactPanel from './components/SupportContactPanel.vue';
import TenantDetailPanel from './components/TenantDetailPanel.vue';
import TenantsTable from './components/TenantsTable.vue';

const PAGE_SIZE: number = 25;
const SEARCH_PAUSE_MS: number = 300;

const { t } = useI18n();
const route = useRoute();
const router = useRouter();

const search = ref(typeof route.query.search === 'string'
  ? route.query.search
  : '');
const typed = refDebounced(search, SEARCH_PAUSE_MS);
const kind = useLocalStorage<string>('nnz.admin.kind', 'all');
const status = useLocalStorage<string>('nnz.admin.status', 'all');
const live = useLocalStorage<string>('nnz.admin.live', 'all');
const page = ref(1);
const filterRow = useTemplateRef<HTMLElement>('filterRow');

useWheelSideways(filterRow);

watch([typed, kind, status, live], () => {
  page.value = 1;
});

const params = computed(() => ({
  search: typed.value.trim(),
  kind: kind.value === 'streamer' || kind.value === 'viewer'
    ? kind.value
    : undefined,
  status: status.value === 'all'
    ? undefined
    : status.value,
  isLive: live.value === 'all'
    ? undefined
    : live.value === 'live',
  page: page.value,
  take: PAGE_SIZE,
}) as const satisfies AdminTenantsParams);

const tenants = useAdminTenants(params);

const rows = computed<AdminTenant[]>(() => tenants.data.value?.data ?? []);
const total = computed(() => Number(tenants.data.value?.total ?? 0));
const pages = computed(() => Math.max(1, Math.ceil(total.value / PAGE_SIZE)));

function optionsOf(group: string, values: readonly string[]): FilterOption[] {
  return values.map((value) => ({
    value,
    label: t(`dashboard.admin.tenants.filters.${group}.${value}`),
  }) as const satisfies FilterOption);
}

const filtered = computed(() => [kind, status, live].some((choice) => choice.value !== 'all'));

function clearFilters(): void {
  kind.value = 'all';
  status.value = 'all';
  live.value = 'all';
}

const kindOptions = computed<FilterOption[]>(() =>
  optionsOf('kind', ['all', 'streamer', 'viewer']));
const statusOptions = computed<FilterOption[]>(() =>
  optionsOf('status', ['all', 'active', 'suspended', 'platform_banned']));
const liveOptions = computed<FilterOption[]>(() =>
  optionsOf('live', ['all', 'live', 'offline']));

const count = computed<string | undefined>(() =>
  tenants.data.value
    ? t('dashboard.admin.tenants.count', { count: total.value })
    : undefined);
const panelState = usePanelState(tenants, (data) =>
  (data.data?.length ?? 0) === 0);
const listError = computed<string>(() =>
  tenants.error.value instanceof ApiError && tenants.error.value.status === 403
    ? t('dashboard.admin.tenants.list.forbidden')
    : t('dashboard.admin.tenants.list.error'),
);

const pane = useQueryPane('user', [], { inLayer: true });
const selectedId = computed<string>(() => pane.id.value ?? '');
const selected = computed<AdminTenant | null>(() =>
  rows.value.find((row) => row.userId === selectedId.value) ?? null);

// The drawer is open while a tenant of this page is in the address; closing it drops the tenant from there.
const detailOpen = computed<boolean>({
  get: () => selected.value !== null,
  set: (open) => {
    if (!open) {
      pane.close();
    }
  },
});

// A streamer owns a channel, so the row opens its console; a viewer has none, so the row opens the detail.
function open({ userId, channel }: AdminTenant): void {
  if (channel) {
    void router.push({
      name: 'dashboard-admin-channels-console',
      params: { channelId: channel.broadcasterId },
    });

    return;
  }

  pane.open(userId);
}
</script>

<template>
  <AdminCollectionPage
    v-model:search="search"
    :title="$t('dashboard.admin.tenants.title')"
    :count="count"
    :page="page"
    :pages="pages"
    :state="panelState"
    :error="tenants.error.value"
    :list-title="$t('dashboard.admin.tenants.list.title')"
    :search-placeholder="$t('dashboard.admin.tenants.search')"
    :description="$t('dashboard.admin.tenants.list.newestFirst')"
    :searched="typed"
    :empty-title="$t('dashboard.admin.tenants.list.emptyTitle')"
    :empty-text="$t('dashboard.admin.tenants.list.empty')"
    :filtered="filtered"
    @clear-filters="clearFilters"
    :error-text="listError"
    @previous="page -= 1"
    @next="page += 1"
    @retry="tenants.refetch()"
  >
    <template #bar>
      <div ref="filterRow" class="flex min-w-0 flex-1 items-center gap-x-4 gap-y-2 max-md:flex-wrap md:overflow-x-auto md:scrollbar-none md:justify-end">
        <div class="flex shrink-0 items-center gap-2">
          <span data-filter-label class="text-sm text-muted-foreground">
            {{ $t('dashboard.admin.tenants.filters.kindLabel') }}
          </span>
          <FilterBar
            v-model="kind"
            :label="$t('dashboard.admin.tenants.filters.kindLabel')"
            :options="kindOptions"
          />
        </div>
        <div class="flex shrink-0 items-center gap-2">
          <span data-filter-label class="text-sm text-muted-foreground">
            {{ $t('dashboard.admin.tenants.filters.statusLabel') }}
          </span>
          <FilterBar
            v-model="status"
            :label="$t('dashboard.admin.tenants.filters.statusLabel')"
            :options="statusOptions"
          />
        </div>
        <div class="flex shrink-0 items-center gap-2">
          <span data-filter-label class="text-sm text-muted-foreground">
            {{ $t('dashboard.admin.tenants.filters.liveLabel') }}
          </span>
          <FilterBar
            v-model="live"
            :label="$t('dashboard.admin.tenants.filters.liveLabel')"
            :options="liveOptions"
          />
        </div>
      </div>
    </template>
    <TenantsTable :rows="rows" :selected-id="selectedId" @open="open" />
    <template #secondary>
      <SupportContactPanel />
    </template>
    <template #panel>
      <SidePanel v-model:open="detailOpen" :label="$t('dashboard.admin.tenants.detail.title')">
        <TenantDetailPanel v-if="selected" :tenant="selected" />
      </SidePanel>
    </template>
  </AdminCollectionPage>
</template>
