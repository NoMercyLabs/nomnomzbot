<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's store: items viewers buy with the currency.
import { useI18n } from 'vue-i18n';

import {
  useCatalogItems,
  useDeleteCatalogItem,
  useUpdateCatalogItem,
  type CatalogItem,
} from '@/api/economy';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

import CatalogDialog from './CatalogDialog.vue';
import CatalogEditor from './CatalogEditor.vue';

type CatalogSort = 'order' | 'name' | 'cost';

defineProps<{ sort: ListSortWithControl<CatalogSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const items = useCatalogItems(channelId);
const update = useUpdateCatalogItem(channelId);
const remove = useDeleteCatalogItem(channelId);

const state = usePanelState(items, (data: readonly CatalogItem[]): boolean =>
  data.length === 0);

function numberOf(row: CatalogItem, key: CatalogSort): number {
  return key === 'cost'
    ? Number(row.cost)
    : Number(row.sortOrder);
}

function detailOf(row: CatalogItem): string {
  return t('dashboard.economy.catalog.cost', { cost: n(Number(row.cost)) });
}

function toggle(row: CatalogItem): void {
  update.mutate({ itemId: row.id, change: { isEnabled: !row.isEnabled } });
}

function removeItem(row: CatalogItem, close: () => void): void {
  close();
  remove.mutate(row.id);
}
</script>

<template>
  <ResourceList
    words="dashboard.economy.catalog"
    pane-key="catalog"
    :rows="items.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.name"
    :detail-of="detailOf"
    :number-of="numberOf"
    :is-off="(row) => !row.isEnabled && can('economy:catalog:update')"
    :can-create="can('economy:catalog:create')"
    @create="adding = true"
    :error="items.error.value"
    @retry="items.refetch()"
  >
    <template #trailing="{ row }">
      <GatedSwitch
        action="economy:catalog:update"
        :model-value="row.isEnabled"
        :aria-label="$t('dashboard.economy.catalog.toggle', { name: row.name })"
        @update:model-value="toggle(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <CatalogEditor :key="row.id" :item="row" @remove="removeItem(row, close)" />
    </template>
  </ResourceList>
  <CatalogDialog v-model:open="adding" />
</template>
