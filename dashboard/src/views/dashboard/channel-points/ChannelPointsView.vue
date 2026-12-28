<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Channel points page: the rewards, and the redeems that wait for an answer.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useRedemptions, useRewardAvailability } from '@/api/rewards';
import BoardCell from '@/components/layout/BoardCell.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import type { BoardPanel } from '@/components/layout/board';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import RedemptionsPanel from './components/RedemptionsPanel.vue';
import RewardCreateDialog from './components/RewardCreateDialog.vue';
import RewardList from './components/RewardList.vue';
import RewardSync from './components/RewardSync.vue';
import type { RewardSort } from './rewardForm';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const availability = useRewardAvailability(channelId);
const redemptions = useRedemptions(channelId);
const creating = ref(false);
const canManage = computed<boolean>(() => can('reward:manage'));

// Only a known "no" turns channel points off; while the answer loads the page stays as it was.
const unavailable = computed(() =>
  availability.data.value?.channelPointsAvailable === false);

const waiting = computed(() =>
  redemptions.data.value?.filter((row) => row.status === 'unfulfilled').length);

const VIEWS = ['rewards', 'redemptions'] as const;

type ChannelPointsTab = (typeof VIEWS)[number];

const specs = () => {
  const rewards = { value: 'rewards', label: t('dashboard.channelPoints.rewards.title') } as const;

  if (unavailable.value)
    return [rewards] as const satisfies readonly TabSpec<ChannelPointsTab>[];

  return [
    rewards,
    {
      value: 'redemptions',
      label: t('dashboard.channelPoints.redemptions.title'),
      count: waiting.value,
    },
  ] as const satisfies readonly TabSpec<ChannelPointsTab>[];
};

const { tabs, view } = useTabbedPage(VIEWS, specs);

const panels = computed((): BoardPanel[] => [
  { id: 'redemptions', label: t('dashboard.channelPoints.redemptions.title') },
]);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<RewardSort>('rewards', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'cost', label: t('dashboard.channelPoints.rewards.sortCost') },
]);
</script>

<template>
  <PageHeader :title="$t('dashboard.channelPoints.title')">
    <template v-if="!unavailable" #actions>
      <PageCreateButton
        :label="$t('dashboard.channelPoints.rewards.new')"
        :disabled-reason="canManage ? undefined : $t('common.readOnly')"
        @create="creating = true"
      />
    </template>
    <template #bar>
      <ListSort v-if="tablet && view === 'rewards'" v-bind="sort.control.value" />
      <PageTabs v-if="tabs.length > 1" :tabs="tabs" />
    </template>
  </PageHeader>
  <RewardCreateDialog v-model:open="creating" />
  <InlineNotice
    v-if="unavailable"
    class="mx-6 mt-4 max-md:mx-4"
    tone="gated"
    data-channel-points-unavailable
  >
    {{ $t('dashboard.channelPoints.unavailable') }}
  </InlineNotice>
  <RewardSync v-else-if="view === 'rewards'" />
  <RewardList
    v-if="view === 'rewards'"
    :sort="sort"
    :sort-in-head="!tablet"
    :unavailable="unavailable"
    @create="creating = true"
  />
  <BoardGrid v-else :panels="panels" :rows="1">
    <BoardCell panel="redemptions" :span="12">
      <RedemptionsPanel />
    </BoardCell>
  </BoardGrid>
</template>
