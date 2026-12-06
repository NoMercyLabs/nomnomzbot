<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new giveaway. It starts as a draft; the editor beside the list opens it for entries.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveGiveaway } from '@/api/giveaways';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { draftFromForm, formFromGiveaway, formProblem, type GiveawayForm } from '../giveawayForm';
import GiveawayFields from './GiveawayFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveGiveaway(channelId);

const form = ref<GiveawayForm>(formFromGiveaway(null));
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  form.value = formFromGiveaway(null);
  error.value = undefined;
});

async function submit(): Promise<void> {
  const problem = formProblem(form.value);

  error.value =
    problem === undefined
      ? undefined
      : t(`dashboard.giveaways.dialog.problem.${problem}`);

  if (error.value !== undefined) return;

  try {
    await save.mutateAsync({ existing: null, draft: draftFromForm(form.value) });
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
    :title="$t('dashboard.giveaways.dialog.newTitle')"
    :description="$t('dashboard.giveaways.dialog.description')"
    :action="$t('dashboard.giveaways.dialog.create')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <GiveawayFields v-model:form="form" />
  </FormDialog>
</template>
