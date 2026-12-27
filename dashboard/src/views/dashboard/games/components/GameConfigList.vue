<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The mini-games viewers play with their points, each with its switch and its settings.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useGameCatalog, useGameConfigs, useSetGameEnabled, type GameConfig } from '@/api/games';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import { standingOf, type GameConfigSort } from '../gameConfigForm';
import { gameName } from '../gameStatus';
import GameConfigEditor from './GameConfigEditor.vue';

defineProps<{ sort: ListSortWithControl<GameConfigSort>; sortInHead: boolean }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const configs = useGameConfigs(channelId);
const catalog = useGameCatalog(channelId);
const setEnabled = useSetGameEnabled(channelId);
const state = usePanelState(configs, (rows) =>
  rows.length === 0);
const actionError = ref<string | undefined>(undefined);

function nameOf(config: GameConfig): string {
  return gameName(catalog.data.value, config.gameType);
}

function detailOf(config: GameConfig): string {
  return [
    t(`dashboard.games.configs.category.${config.category.toLowerCase()}`),
    ...(config.requires18Plus
      ? [t('dashboard.games.configs.age')]
      : []),
    t(`dashboard.games.configs.standings.${standingOf(config.permission)}`),
  ].join(' · ');
}

function flip(config: GameConfig): void {
  actionError.value = undefined;

  setEnabled.mutate({ config, enabled: !config.isEnabled }, {
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}
</script>

<template>
  <!-- A game with no highest bet sorts as the highest. -->
  <ResourceList
    words="dashboard.games.configs"
    pane-key="game"
    :rows="configs.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="nameOf"
    :tag-of="(config) => config.gameType"
    :detail-of="detailOf"
    :number-of="(config) => Number(config.maxBet ?? Number.MAX_VALUE)"
    :action-error="actionError"
    :is-off="(config) => !config.isEnabled && can('economy:games:write')"
    :error="configs.error.value"
    @retry="configs.refetch()"
  >
    <template #trailing="{ row }">
      <GatedSwitch
        action="economy:games:write"
        :model-value="row.isEnabled"
        :disabled="setEnabled.isPending.value"
        :aria-label="$t('dashboard.games.configs.toggle', { name: nameOf(row) })"
        @update:model-value="flip(row)"
      />
    </template>
    <template #editor="{ row }">
      <GameConfigEditor :key="row.id" :config="row" :name="nameOf(row)" />
    </template>
  </ResourceList>
</template>
