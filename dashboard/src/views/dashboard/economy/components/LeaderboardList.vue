<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The leaderboards the channel runs: what each one ranks and for which period. The switch of a row shows the
// leaderboard to viewers or hides it.
import { useI18n } from 'vue-i18n';

import {
  useDeleteLeaderboardConfig,
  useLeaderboardConfigs,
  useSaveLeaderboardConfig,
  type LeaderboardConfig,
} from '@/api/economy';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

import { visibilityChange } from '../economyForms';
import LeaderboardDialog from './LeaderboardDialog.vue';
import LeaderboardEditor from './LeaderboardEditor.vue';

defineProps<{ sort: ListSortWithControl<'name' | 'places'>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const configs = useLeaderboardConfigs(channelId);
const save = useSaveLeaderboardConfig(channelId);
const remove = useDeleteLeaderboardConfig(channelId);

const state = usePanelState(configs, (data: readonly LeaderboardConfig[]): boolean =>
  data.length === 0);

function nameOf(row: LeaderboardConfig): string {
  return t(`dashboard.economy.leaderboards.metrics.${row.metric}`);
}

function detailOf(row: LeaderboardConfig): string {
  return t('dashboard.economy.leaderboards.detail', {
    scope: t(`dashboard.economy.leaderboards.scopes.${row.scope}`),
    period: t(`dashboard.economy.leaderboards.periods.${row.period}`),
    top: Number(row.topN),
  });
}

function toggle(row: LeaderboardConfig): void {
  save.mutate(visibilityChange(row));
}

function removeBoard(row: LeaderboardConfig, close: () => void): void {
  close();
  remove.mutate(row.id);
}
</script>

<template>
  <ResourceList
    words="dashboard.economy.leaderboards"
    pane-key="leaderboard"
    :rows="configs.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="nameOf"
    :detail-of="detailOf"
    :tag-of="(row) => row.id"
    :number-of="(row) => Number(row.topN)"
    :can-create="can('economy:leaderboards:config:write')"
    @create="adding = true"
    :error="configs.error.value"
    @retry="configs.refetch()"
  >
    <template #end="{ row }">
      <StatusBadge
        v-if="!row.isPublic"
        tone="off"
        :label="$t('dashboard.economy.leaderboards.private')"
      />
    </template>
    <template v-if="can('economy:leaderboards:config:write')" #trailing="{ row }">
      <GatedSwitch
        action="economy:leaderboards:config:write"
        :model-value="row.isPublic"
        :aria-label="$t('dashboard.economy.leaderboards.toggle', { name: nameOf(row) })"
        @update:model-value="toggle(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <LeaderboardEditor
        :key="row.id"
        :config="row"
        :title="nameOf(row)"
        @remove="removeBoard(row, close)"
      />
    </template>
  </ResourceList>
  <LeaderboardDialog v-model:open="adding" />
</template>
