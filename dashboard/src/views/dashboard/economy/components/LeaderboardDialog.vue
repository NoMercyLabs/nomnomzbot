<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Add a leaderboard: what it ranks, and whether viewers can see it.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveLeaderboardConfig } from '@/api/economy';
import FormDialog from '@/components/layout/FormDialog.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { leaderboardChange, leaderboardForm, type LeaderboardForm } from '../economyForms';
import LeaderboardFields from './LeaderboardFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveLeaderboardConfig(channelId);

const form = ref<LeaderboardForm>(leaderboardForm(null));
const isPublic = ref(true);
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  form.value = leaderboardForm(null);
  isPublic.value = true;
  error.value = undefined;
});

async function submit(): Promise<void> {
  if (form.value.scope === 'jar' && form.value.jarId === '') {
    error.value = t('dashboard.economy.leaderboards.dialog.jarRequired');

    return;
  }

  error.value = undefined;

  try {
    await save.mutateAsync(leaderboardChange(form.value, { id: null, isPublic: isPublic.value }));
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');

    return;
  }

  open.value = false;
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.economy.leaderboards.dialog.newTitle')"
    :description="$t('dashboard.economy.leaderboards.dialog.description')"
    :action="$t('dashboard.economy.leaderboards.dialog.save')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <LeaderboardFields v-model:form="form" />
    <SettingRow
      v-model="isPublic"
      :title="$t('dashboard.economy.leaderboards.dialog.public')"
      :description="$t('dashboard.economy.leaderboards.dialog.publicHelp')"
    />
  </FormDialog>
</template>
