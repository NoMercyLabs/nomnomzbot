<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new reward, with every setting at once. Twitch makes a reward switched on and running, so one that starts off
// or paused is changed right after.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateReward, useUpdateReward, type RewardChange } from '@/api/rewards';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { newRewardForm, newRewardOf, problemOf, type RewardForm } from '../rewardForm';
import RewardFields from './RewardFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateReward(channelId);
const update = useUpdateReward(channelId);

const form = ref<RewardForm>(newRewardForm());
const enabled = ref(true);
const error = ref<string | undefined>(undefined);

watch(open, (shown) => {
  if (!shown) return;

  form.value = newRewardForm();
  enabled.value = true;
  error.value = undefined;
});

// A refusal speaks about the reaction it saw; another pick makes it stale.
watch(() => [form.value.mode, form.value.target], () => {
  error.value = undefined;
});

function switchesAfterCreate(): RewardChange | null {
  if (enabled.value && !form.value.isPaused)
    return null;

  return {
    ...(enabled.value
      ? {}
      : { isEnabled: false }),
    ...(form.value.isPaused
      ? { isPaused: true }
      : {}),
  };
}

async function save(): Promise<void> {
  const rewardId = await create.mutateAsync(newRewardOf(form.value));
  const change = switchesAfterCreate();

  if (rewardId !== null && change !== null) {
    await update.mutateAsync({ rewardId, change });
  }
}

async function submit(): Promise<void> {
  const problem = problemOf(form.value);

  error.value = problem === undefined
    ? undefined
    : t(problem);

  if (problem !== undefined) return;

  try {
    await save();
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-reward-dialog
    class="sm:max-w-3xl"
    :title="$t('dashboard.channelPoints.rewards.create.title')"
    :description="$t('dashboard.channelPoints.rewards.create.description')"
    :action="$t('dashboard.channelPoints.rewards.create.action')"
    :pending="create.isPending.value || update.isPending.value"
    :error="error"
    @submit="submit"
  >
    <template #header-action>
      <LabeledSwitch
        v-model="enabled"
        data-field="isEnabled"
        action="reward:manage"
        :label="$t('dashboard.channelPoints.rewards.dialog.enabledSwitch')"
      />
    </template>
    <RewardFields v-model:form="form" limits-open />
  </FormDialog>
</template>
