<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's savings jars: shared pots viewers put currency into toward a goal. An open jar takes
// money; a closed jar keeps its balance.
import { useI18n } from 'vue-i18n';

import {
  useDeleteSavingsJar,
  useSavingsJars,
  useUpdateSavingsJar,
  type SavingsJar,
} from '@/api/economy';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

import JarDialog from './JarDialog.vue';
import JarEditor from './JarEditor.vue';
import JarInvites from './JarInvites.vue';

type JarSort = 'name' | 'created' | 'balance';

defineProps<{ sort: ListSortWithControl<JarSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const jars = useSavingsJars(channelId);
const update = useUpdateSavingsJar(channelId);
const remove = useDeleteSavingsJar(channelId);

const state = usePanelState(jars, (data: readonly SavingsJar[]): boolean =>
  data.length === 0);

function numberOf(row: SavingsJar, key: JarSort): number {
  return key === 'created'
    ? Date.parse(row.createdAt)
    : Number(row.balance);
}

function detailOf(row: SavingsJar): string {
  const balance = n(Number(row.balance));

  if (row.goalAmount === null || row.goalAmount === undefined)
    return t('dashboard.economy.jars.balance', { balance });

  return t('dashboard.economy.jars.progress', { balance, goal: n(Number(row.goalAmount)) });
}

function removeJar(row: SavingsJar, close: () => void): void {
  close();
  remove.mutate(row.id);
}
</script>

<template>
  <ResourceList
    words="dashboard.economy.jars"
    pane-key="jar"
    :rows="jars.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.name"
    :detail-of="detailOf"
    :number-of="numberOf"
    :can-create="can('economy:jars:create')"
    @create="adding = true"
    :error="jars.error.value"
    @retry="jars.refetch()"
  >
    <template #above>
      <JarInvites />
    </template>
    <template #end="{ row }">
      <StatusBadge
        v-if="!row.isOpen && can('economy:jars:update')"
        tone="off"
        :label="$t('dashboard.economy.jars.closed')"
      />
    </template>
    <template #trailing="{ row }">
      <GatedSwitch
        action="economy:jars:update"
        :model-value="row.isOpen"
        :aria-label="$t('dashboard.economy.jars.toggle', { name: row.name })"
        @update:model-value="update.mutate({ jarId: row.id, change: { isOpen: !row.isOpen } })"
      />
    </template>
    <template #editor="{ row, close }">
      <JarEditor :key="row.id" :jar="row" @remove="removeJar(row, close)" />
    </template>
  </ResourceList>
  <JarDialog v-model:open="adding" />
</template>
