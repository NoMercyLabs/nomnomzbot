<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's rewards: what each costs, what it runs and whether it is on.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import Gem from '~icons/nnz/gem';

import { useCommands } from '@/api/commands';
import { usePipelines } from '@/api/pipelines';
import { useDeleteReward, useRewards, useUpdateReward, type Reward } from '@/api/rewards';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { ensureWords, schemaWords } from '@/i18n';
import { boundTarget, type PickedTarget } from '@/lib/bindingTarget';
import { errorText } from '@/lib/errors';
import { actionTitle, pipelineWords } from '@/views/dashboard/pipelines/components/stepWords';

import type { RewardSort } from '../rewardForm';
import RewardEditor from './RewardEditor.vue';

// unavailable: the channel has no channel points on Twitch, so no reward can be switched on or off.
const props = defineProps<{
  sort: ListSortWithControl<RewardSort>;
  sortInHead: boolean;
  unavailable: boolean;
}>();

defineEmits<{ create: [] }>();

const { t, te, n } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const rewards = useRewards(channelId);
const pipelines = usePipelines(channelId);
const commands = useCommands(channelId);

// An action is named with the pipeline editor's words.
void ensureWords(schemaWords);
void ensureWords(pipelineWords);

const update = useUpdateReward(channelId);
const remove = useDeleteReward(channelId);
const pane = useQueryPane('reward');
const state = usePanelState(rewards, (rows) =>
  rows.length === 0);
const actionError = ref<string | undefined>(undefined);

const pipelineNames = computed(() =>
  new Map((pipelines.data.value ?? []).map((item) =>
    [item.id, item.name] as const)));

const commandNames = computed(() =>
  new Map((commands.data.value ?? []).map((item) =>
    [item.id, `!${item.name}`] as const)));

// The name of the bound command, action or pipeline; nothing while its list is not in.
function boundName(target: PickedTarget | null): string | undefined {
  if (target === null)
    return undefined;

  if (target.kind === 'action')
    return actionTitle(target.actionType ?? '', { t, te });

  return target.kind === 'command'
    ? commandNames.value.get(target.id)
    : pipelineNames.value.get(target.id);
}

// A reward runs what is bound to it, or else answers in chat, or else only lands in the queue.
function runs(reward: Reward): string {
  const bound = boundName(boundTarget(reward.target, reward.pipelineId));

  return bound ?? (reward.response || t('dashboard.channelPoints.rewards.runsNothing'));
}

function detailOf(reward: Reward): string {
  const count = Number(reward.cost);
  const cost = t('dashboard.channelPoints.rewards.costValue', { count, shown: n(count) });

  return `${cost} · ${runs(reward)}`;
}

function switchable(reward: Reward): boolean {
  return reward.isManageable && !props.unavailable;
}

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

function flip(reward: Reward): void {
  actionError.value = undefined;
  update.mutate({ rewardId: reward.id, change: { isEnabled: !reward.isEnabled } }, { onError });
}

function removeReward(reward: Reward, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(reward.id, { onError });
}
</script>

<template>
  <ResourceList
    words="dashboard.channelPoints.rewards"
    pane-key="reward"
    :rows="rewards.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(reward) => reward.title"
    :detail-of="detailOf"
    :number-of="(reward) => Number(reward.cost)"
    :action-error="actionError"
    :is-off="(reward) => reward.isOnTwitch && !reward.isEnabled && can('reward:manage')"
    :error="rewards.error.value"
    :can-create="can('reward:manage') && !unavailable"
    @create="$emit('create')"
    @retry="rewards.refetch()"
  >
    <template #leading="{ row }">
      <span
        class="flex size-9 flex-none items-center justify-center overflow-hidden rounded-md bg-muted text-muted-foreground"
        :style="row.backgroundColor ? { backgroundColor: row.backgroundColor } : undefined"
        aria-hidden="true"
      >
        <img v-if="row.imageUrl" :src="row.imageUrl" alt="" class="size-full object-cover">
        <Gem v-else class="size-5" />
      </span>
    </template>
    <template #end="{ row }">
      <StatusBadge
        v-if="!row.isOnTwitch"
        tone="off"
        :label="$t('dashboard.channelPoints.rewards.notOnTwitch')"
        data-reward-not-on-twitch
      />
      <StatusBadge
        v-else-if="row.isPaused"
        tone="off"
        :label="$t('dashboard.channelPoints.rewards.paused')"
      />
    </template>
    <template #trailing="{ row }">
      <GatedSwitch
        action="reward:manage"
        data-reward-enabled
        :model-value="row.isEnabled"
        :disabled="!switchable(row)"
        :aria-label="$t('dashboard.channelPoints.rewards.enabled', { title: row.title })"
        @update:model-value="flip(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <RewardEditor
        :key="row.id"
        :reward="row"
        :switchable="switchable(row)"
        @remove="removeReward(row, close)"
        @duplicated="pane.open"
      />
    </template>
  </ResourceList>
</template>
