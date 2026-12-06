<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The Games page: the chat games the bot runs, and the mini-games viewers play with their points.
import { useI18n } from 'vue-i18n';

import ListSort from '@/components/layout/ListSort.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCan } from '@/composables/useCan';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import GameConfigList from './components/GameConfigList.vue';
import GamePlay from './components/GamePlay.vue';
import type { GameConfigSort } from './gameConfigForm';

const { t } = useI18n();
const { can } = useCan();

const VIEWS = ['play', 'configs'] as const;

type GamesTab = (typeof VIEWS)[number];

const specs = (): readonly TabSpec<GamesTab>[] => [
  {
    value: 'play',
    label: t('dashboard.games.play'),
    read: 'games:session:read',
  },
  {
    value: 'configs',
    label: t('dashboard.games.configs.title'),
    read: 'economy:games:read',
  },
];
const { tabs, view } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<GameConfigSort>('mini-games', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'maxBet',
    label: t('dashboard.games.configs.fields.maxBet'),
    newestFirst: true,
  },
]);
</script>

<template>
  <PageHeader :title="t('dashboard.games.title')">
    <template #bar>
      <ListSort v-if="tablet && view === 'configs'" v-bind="sort.control.value" />
      <PageTabs v-if="tabs.length > 1" :tabs="tabs" />
    </template>
  </PageHeader>
  <GamePlay v-if="view === 'play' && can('games:session:read')" />
  <GameConfigList
    v-else-if="view === 'configs' && can('economy:games:read')"
    :sort="sort"
    :sort-in-head="!tablet"
  />
</template>
