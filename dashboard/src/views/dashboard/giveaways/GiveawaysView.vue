<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The Giveaways page: the giveaways, and the pools of codes their winners receive.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCan } from '@/composables/useCan';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import CodePoolList from './components/CodePoolList.vue';
import GiveawayList from './components/GiveawayList.vue';
import type { CodePoolSort, GiveawaySort } from './giveawayStatus';

const { t } = useI18n();
const { can } = useCan();

const adding = ref(false);
const addingPool = ref(false);

const VIEWS = ['giveaways', 'pools'] as const;

type GiveawaysTab = (typeof VIEWS)[number];

const specs = (): readonly TabSpec<GiveawaysTab>[] => [
  {
    value: 'giveaways',
    label: t('dashboard.giveaways.title'),
    read: 'giveaways:read',
    action: {
      label: t('dashboard.giveaways.new'),
      write: 'giveaways:write',
      run: (): void => {
        adding.value = true;
      },
    },
  },
  {
    value: 'pools',
    label: t('dashboard.giveaways.pools.title'),
    read: 'giveaways:codes:write',
    action: {
      label: t('dashboard.giveaways.pools.new'),
      write: 'giveaways:codes:write',
      run: (): void => {
        addingPool.value = true;
      },
    },
  },
];

const { tabs, view, action, canAct } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<GiveawaySort>('giveaways', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'entries',
    label: t('dashboard.giveaways.sortEntries'),
    newestFirst: true,
  },
]);
const poolSort = useListSortControl<CodePoolSort>('code-pools', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'available', label: t('dashboard.giveaways.pools.sortAvailable') },
]);
</script>

<template>
  <PageHeader :title="t('dashboard.giveaways.title')">
    <template #actions>
      <PageCreateButton
        v-if="canAct && action"
        :key="view"
        :data-giveaway-new="view === 'giveaways' ? '' : undefined"
        :data-pool-new="view === 'pools' ? '' : undefined"
        :label="action.label"
        @create="action.run()"
      />
    </template>
    <template #bar>
      <template v-if="tablet">
        <ListSort v-if="view === 'giveaways'" v-bind="sort.control.value" />
        <ListSort v-else v-bind="poolSort.control.value" />
      </template>
      <PageTabs v-if="tabs.length > 1" :tabs="tabs" />
    </template>
  </PageHeader>
  <GiveawayList
    v-if="view === 'giveaways' && can('giveaways:read')"
    v-model:adding="adding"
    :sort="sort"
    :sort-in-head="!tablet"
  />
  <CodePoolList
    v-else-if="view === 'pools' && can('giveaways:codes:write')"
    v-model:adding="addingPool"
    :sort="poolSort"
    :sort-in-head="!tablet"
  />
</template>
