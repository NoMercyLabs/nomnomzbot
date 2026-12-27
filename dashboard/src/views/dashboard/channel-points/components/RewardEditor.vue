<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open reward beside the list. A reward another app made on Twitch can be read here but not changed.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import Copy from '~icons/nnz/file-copy';

import {
  fetchRewardBlastRadius,
  useCreateReward,
  useUpdateReward,
  type Reward,
} from '@/api/rewards';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';

import { changeOf, copyOf, formOfReward, problemOf, type RewardForm } from '../rewardForm';
import RewardFields from './RewardFields.vue';
import RewardTakeOver from './RewardTakeOver.vue';
import { TITLE_MAX } from './rewardLimits';

// switchable: the on/off switch works (the channel has channel points, and the bot made the reward).
const props = defineProps<{ reward: Reward; switchable: boolean }>();
const emit = defineEmits<{ remove: []; duplicated: [id: string] }>();

const { t, te } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const update = useUpdateReward(channelId);
const toggle = useUpdateReward(channelId);
const create = useCreateReward(channelId);

const canManage = computed(() => can('reward:manage'));

function problemText(form: RewardForm): string | undefined {
  const problem = problemOf(form);

  return problem === undefined
    ? undefined
    : t(problem);
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<RewardForm>({
  saved: () => formOfReward(props.reward),
  problem: problemText,
  send: async (draft) => {
    await update.mutateAsync({ rewardId: props.reward.id, change: changeOf(draft, props.reward) });
  },
});

async function flip(isEnabled: boolean): Promise<void> {
  await attempt(async () => {
    await toggle.mutateAsync({ rewardId: props.reward.id, change: { isEnabled } });
  });
}

// The rename sends the title alone, so the other fields of an open edit stay unsent.
async function rename(title: string): Promise<void> {
  if (title === '')
    throw new Error(t('dashboard.channelPoints.rewards.dialog.titleRequired'));

  if (title.length > TITLE_MAX)
    throw new Error(t('dashboard.channelPoints.rewards.dialog.titleTooLong', { max: TITLE_MAX }));

  await update.mutateAsync({ rewardId: props.reward.id, change: { title } });
  // An open edit holds the old name, and saving it would undo the rename.
  form.value.title = title;
}

async function countConsequences(): Promise<string[]> {
  const radius = await fetchRewardBlastRadius(channelId.value as string, props.reward.id);
  const lines = blastLines(radius, t, te);

  return lines.length > 0
    ? lines
    : [t('dashboard.channelPoints.rewards.delete.nothing')];
}

// The copy starts switched off, so it never goes live by surprise.
async function duplicate(): Promise<void> {
  const tail = ` ${t('dashboard.channelPoints.rewards.duplicate.tail')}`;
  const title = `${props.reward.title.slice(0, TITLE_MAX - tail.length)}${tail}`;

  await attempt(async () => {
    const rewardId = await create.mutateAsync(copyOf(props.reward, title));

    if (rewardId === null) return;

    await toggle.mutateAsync({ rewardId, change: { isEnabled: false } });
    emit('duplicated', rewardId);
  });
}
</script>

<template>
  <ResourceEditor
    data-reward-editor
    :title="reward.title"
    :writable="canManage && reward.isManageable"
    :deletable="canManage"
    :dirty-count="dirtyCount"
    :saving="update.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.channelPoints.rewards.delete.title', { title: reward.title })"
    :confirm-description="$t(reward.isManageable
      ? 'dashboard.channelPoints.rewards.delete.description'
      : 'dashboard.channelPoints.rewards.delete.foreignDescription')"
    :confirm-action="$t('dashboard.channelPoints.rewards.delete.action')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="reward:manage"
        :model-value="reward.isEnabled"
        :disabled="!switchable || toggle.isPending.value"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        @update:model-value="flip"
      />
    </template>
    <template #before>
      <RenameControl
        :name="reward.title"
        :can-write="canManage && reward.isManageable"
        :max-length="TITLE_MAX"
        :save="rename"
      />
      <!-- Outside the locked scope: taking over is the one thing a reward like this allows. -->
      <p v-if="!reward.isManageable" data-reward-unmanageable class="text-sm text-muted-foreground">
        {{ $t('dashboard.channelPoints.rewards.dialog.unmanageable') }}
      </p>
      <RewardTakeOver v-if="!reward.isManageable && reward.isOnTwitch" :reward="reward" />
    </template>
    <!-- A locked form cannot unfold its limits, so they start open there. -->
    <RewardFields
      v-model:form="form"
      :locked="!reward.isManageable"
      :limits-open="!canManage || !reward.isManageable"
    />
    <template v-if="canManage" #extra>
      <Button
        type="button"
        variant="outline"
        size="sm"
        data-reward-duplicate
        :disabled="create.isPending.value"
        @click="duplicate"
      >
        <Copy aria-hidden="true" />
        {{ $t('dashboard.channelPoints.rewards.duplicate.button') }}
      </Button>
    </template>
  </ResourceEditor>
</template>
