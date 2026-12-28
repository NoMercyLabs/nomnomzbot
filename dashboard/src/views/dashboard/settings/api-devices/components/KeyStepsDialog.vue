<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Changes which steps an existing key may run. A key without a list works as before until the person confirms
// once that a list replaces that, because the bot never takes a list away again.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSetAutomationTokenSteps, type AutomationToken } from '@/api/automationTokens';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

import KeyStepPicker from './KeyStepPicker.vue';
import { useStepPicks } from './useKeySteps';

const props = defineProps<{ token: AutomationToken }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const change = useSetAutomationTokenSteps(channelId);

const asking = ref(false);
const error = ref<string | undefined>(undefined);
const hasList = computed(() => Array.isArray(props.token.allowedSteps));

// A key without a list that is pinned to some pipelines or commands runs no other step today.
const { picks, waitReason, reset } = useStepPicks(() => {
  const unlisted = props.token.allowedTargets.length > 0
    ? []
    : null;

  return props.token.allowedSteps ?? unlisted;
});

watch(open, () => {
  error.value = undefined;
  reset();
});

async function save(): Promise<void> {
  error.value = undefined;

  try {
    await change.mutateAsync({ tokenId: props.token.id, allowedSteps: picks.value });
    open.value = false;
  } catch (failure) {
    error.value = errorText(failure, t);
  }

  asking.value = false;
}

function submit(): void {
  if (hasList.value) {
    void save();
  } else {
    asking.value = true;
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="key-steps"
    :title="$t('dashboard.settings.apiDevices.steps.dialog.title')"
    :description="$t('dashboard.settings.apiDevices.steps.dialog.description', { name: token.name })"
    :action="$t('dashboard.settings.apiDevices.steps.dialog.action')"
    :pending="change.isPending.value"
    :disabled-reason="waitReason"
    :error="error"
    @submit="submit"
  >
    <InlineNotice v-if="!hasList" data-no-list tone="info">
      {{ $t('dashboard.settings.apiDevices.steps.dialog.noList') }}
    </InlineNotice>
    <KeyStepPicker v-model="picks" />
  </FormDialog>
  <ConfirmDialog
    v-model:open="asking"
    tone="default"
    :title="$t('dashboard.settings.apiDevices.steps.confirm.title', { name: token.name })"
    :description="$t('dashboard.settings.apiDevices.steps.confirm.description')"
    :consequences="[
      $t('dashboard.settings.apiDevices.steps.confirm.only', { count: picks.length }),
      $t('dashboard.settings.apiDevices.steps.confirm.forGood'),
    ]"
    :action="$t('dashboard.settings.apiDevices.steps.confirm.action')"
    :pending="change.isPending.value"
    @confirm="save"
  />
</template>
