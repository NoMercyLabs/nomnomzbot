<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Economy page: the channel's currency, how viewers earn it, and the savings jars.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { AccountSort } from '@/api/economy';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import BalanceList from './components/BalanceList.vue';
import CatalogList from './components/CatalogList.vue';
import CurrencyPanel from './components/CurrencyPanel.vue';
import EarningRules from './components/EarningRules.vue';
import JarList from './components/JarList.vue';
import LeaderboardList from './components/LeaderboardList.vue';

const { t } = useI18n();

const addingRule = ref(false);
const addingJar = ref(false);
const addingItem = ref(false);
const addingBoard = ref(false);

const VIEWS = ['currency', 'balances', 'rules', 'jars', 'catalog', 'leaderboards'] as const;

type EconomyView = (typeof VIEWS)[number];

// Each tab needs the read key of its own endpoint; its New button needs the key that creates.
const specs = (): readonly TabSpec<EconomyView>[] => [
  {
    value: 'currency',
    label: t('dashboard.economy.tabs.currency'),
    read: 'economy:config:read',
  },
  {
    value: 'balances',
    label: t('dashboard.economy.tabs.balances'),
    read: 'economy:accounts:read',
  },
  {
    value: 'rules',
    label: t('dashboard.economy.tabs.rules'),
    read: 'economy:earning-rules:read',
    action: {
      label: t('dashboard.economy.rules.new'),
      write: 'economy:earning-rules:write',
      run: (): void => {
        addingRule.value = true;
      },
    },
  },
  {
    value: 'jars',
    label: t('dashboard.economy.tabs.jars'),
    read: 'economy:jars:read',
    action: {
      label: t('dashboard.economy.jars.new'),
      write: 'economy:jars:create',
      run: (): void => {
        addingJar.value = true;
      },
    },
  },
  {
    value: 'catalog',
    label: t('dashboard.economy.tabs.catalog'),
    read: 'economy:catalog:read',
    action: {
      label: t('dashboard.economy.catalog.new'),
      write: 'economy:catalog:create',
      run: (): void => {
        addingItem.value = true;
      },
    },
  },
  {
    value: 'leaderboards',
    label: t('dashboard.economy.tabs.leaderboards'),
    read: 'economy:leaderboards:config:read',
    action: {
      label: t('dashboard.economy.leaderboards.new'),
      write: 'economy:leaderboards:config:write',
      run: (): void => {
        addingBoard.value = true;
      },
    },
  },
];

const { tabs, view, action, canAct } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const balanceSort = useListSortControl<AccountSort>('balances', () => [
  {
    value: 'balance',
    label: t('dashboard.economy.balances.sortBalance'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
]);
const ruleSort = useListSortControl<'name' | 'amount'>('earning-rules', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'amount',
    label: t('dashboard.economy.rules.sortAmount'),
    newestFirst: true,
  },
]);
const jarSort = useListSortControl<'name' | 'created' | 'balance'>('jars', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  {
    value: 'balance',
    label: t('dashboard.economy.balances.sortBalance'),
    newestFirst: true,
  },
]);
const catalogSort = useListSortControl<'order' | 'name' | 'cost'>('store', () => [
  { value: 'order', label: t('dashboard.economy.catalog.sortOrder') },
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'cost', label: t('dashboard.economy.catalog.dialog.cost') },
]);
const leaderboardSort = useListSortControl<'name' | 'places'>('leaderboards', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'places',
    label: t('dashboard.economy.leaderboards.sortPlaces'),
    newestFirst: true,
  },
]);
</script>

<template>
  <PageHeader :title="$t('dashboard.economy.title')">
    <template #actions>
      <PageCreateButton
        v-if="canAct && action"
        :key="view"
        :label="action.label"
        @create="action.run()"
      />
    </template>
    <template #bar>
      <!-- Each tab lists its own things, so each keeps its own sort. -->
      <template v-if="tablet">
        <ListSort v-if="view === 'balances'" v-bind="balanceSort.control.value" />
        <ListSort v-else-if="view === 'rules'" v-bind="ruleSort.control.value" />
        <ListSort v-else-if="view === 'jars'" v-bind="jarSort.control.value" />
        <ListSort v-else-if="view === 'catalog'" v-bind="catalogSort.control.value" />
        <ListSort v-else-if="view === 'leaderboards'" v-bind="leaderboardSort.control.value" />
      </template>
      <PageTabs :tabs="tabs" />
    </template>
  </PageHeader>
  <PageBody v-if="view === 'currency'">
    <CurrencyPanel />
  </PageBody>
  <BalanceList v-else-if="view === 'balances'" :sort="balanceSort" :sort-in-head="!tablet" />
  <EarningRules
    v-else-if="view === 'rules'"
    v-model:adding="addingRule"
    :sort="ruleSort"
    :sort-in-head="!tablet"
  />
  <JarList
    v-else-if="view === 'jars'"
    v-model:adding="addingJar"
    :sort="jarSort"
    :sort-in-head="!tablet"
  />
  <CatalogList
    v-else-if="view === 'catalog'"
    v-model:adding="addingItem"
    :sort="catalogSort"
    :sort-in-head="!tablet"
  />
  <LeaderboardList
    v-else-if="view === 'leaderboards'"
    v-model:adding="addingBoard"
    :sort="leaderboardSort"
    :sort-in-head="!tablet"
  />
</template>
