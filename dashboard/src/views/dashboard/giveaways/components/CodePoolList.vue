<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The pools of codes that winners receive. The codes stay secret: the list only shows counts.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCodePools, useDeleteCodePool, type CodePool } from '@/api/giveaways';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useChannelIdWhen } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import CodePoolDialog from '../CodePoolDialog.vue';
import type { CodePoolSort } from '../giveawayStatus';
import CodePoolEditor from './CodePoolEditor.vue';

defineProps<{ sort: ListSortWithControl<CodePoolSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();
const pools = useCodePools(useChannelIdWhen('giveaways:codes:read'));
const remove = useDeleteCodePool(channelId);
const state = usePanelState(pools, (rows) =>
  rows.length === 0);
const actionError = ref<string | undefined>(undefined);

function detailOf(row: CodePool): string {
  return t('dashboard.giveaways.pools.counts', {
    available: n(Number(row.available)),
    total: n(Number(row.total)),
  });
}

function removePool(row: CodePool, close: () => void): void {
  actionError.value = undefined;
  close();

  remove.mutate(row.id, {
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}
</script>

<template>
  <ResourceList
    words="dashboard.giveaways.pools"
    pane-key="pool"
    :rows="pools.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.name"
    :detail-of="detailOf"
    :number-of="(row) => Number(row.available)"
    :action-error="actionError"
    can-create
    @create="adding = true"
    :error="pools.error.value"
    @retry="pools.refetch()"
  >
    <template #editor="{ row, close }">
      <CodePoolEditor :key="row.id" :pool="row" @remove="removePool(row, close)" />
    </template>
  </ResourceList>
  <CodePoolDialog v-model:open="adding" />
</template>
