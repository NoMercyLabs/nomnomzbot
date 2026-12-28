<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The people who belong to one tenant: owner, management members, community members and seen viewers.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { type TenantMember, useTenantMembers } from '@/api/adminTenants';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { humanize } from '@/lib/text';

const props = defineProps<{ tenantId: string }>();

const { t } = useI18n();

const search = ref('');
const typed = refDebounced(search, 300);
const members = useTenantMembers(() => props.tenantId, typed);

type MemberSort = 'name' | 'relation';

const sort = useListSortControl<MemberSort>('admin-tenant-members', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'relation', label: t('dashboard.admin.tenants.members.sort.relation') },
]);
const rows = computed<TenantMember[]>(() =>
  sort.sorted(members.data.value?.data ?? [], (row, key) => {
    switch (key) {
      case 'name':
        return row.displayName;
      case 'relation':
        return row.relation;
    }
  }));
const state = usePanelState(members, (page) =>
  (page.data?.length ?? 0) === 0);
</script>

<template>
  <ListPanel
    v-model="search"
    one-of-several
    :title="t('dashboard.admin.tenants.members.title')"
    :placeholder="t('dashboard.admin.tenants.members.search')"
    :state="state"
    :error="members.error.value"
    :searched="typed"
    :empty-title="t('dashboard.admin.tenants.members.emptyTitle')"
    :empty-text="t('dashboard.admin.tenants.members.empty')"
    :error-text="t('dashboard.admin.tenants.members.error')"
    @retry="members.refetch()"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </template>
    <SummaryRow
      v-for="row in rows"
      :key="row.userId"
      data-member-row
      :title="row.displayName"
      :detail="t(`dashboard.admin.tenants.members.relation.${row.relation}`, humanize(row.relation))"
    />
  </ListPanel>
</template>
