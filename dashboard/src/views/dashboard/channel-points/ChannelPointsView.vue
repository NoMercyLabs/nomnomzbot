<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useRewardAvailability } from '@/api/rewards';
import BoardCell from '@/components/layout/BoardCell.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import type { BoardPanel } from '@/components/layout/board';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import RedemptionsPanel from './components/RedemptionsPanel.vue';
import RewardEditDialog from './components/RewardEditDialog.vue';
import RewardsPanel from './components/RewardsPanel.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const availability = useRewardAvailability(channelId);
const creating = ref(false);
const canManage = computed<boolean>(() => can('reward:manage'));

// Only a known "no" turns channel points off; while the answer loads the page stays as it was.
const unavailable = computed(() =>
  availability.data.value?.channelPointsAvailable === false);

const panels = computed((): BoardPanel[] => {
  const rewards = { id: 'rewards', label: t('dashboard.channelPoints.rewards.title') };

  if (unavailable.value)
    return [rewards];

  return [{ id: 'redemptions', label: t('dashboard.channelPoints.redemptions.title') }, rewards];
});
</script>

<template>
  <PageHeader :title="$t('dashboard.channelPoints.title')" :crumb="$t('dashboard.channelPoints.crumb')">
    <template v-if="!unavailable" #actions>
      <PageCreateButton
        :label="$t('dashboard.channelPoints.rewards.new')"
        :disabled-reason="canManage ? undefined : $t('common.readOnly')"
        @create="creating = true"
      />
    </template>
  </PageHeader>
  <RewardEditDialog v-model:open="creating" :reward="null" />
  <InlineNotice v-if="unavailable" tone="gated" data-channel-points-unavailable>
    {{ $t('dashboard.channelPoints.unavailable') }}
  </InlineNotice>
  <BoardGrid :panels="panels" :rows="1">
    <BoardCell v-if="!unavailable" panel="redemptions" :span="6">
      <RedemptionsPanel />
    </BoardCell>
    <BoardCell panel="rewards" :span="unavailable ? 12 : 6">
      <RewardsPanel />
    </BoardCell>
  </BoardGrid>
</template>
