<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new savings jar: a name, an optional line about it, and an optional goal. It starts open.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateSavingsJar } from '@/api/economy';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { jarChange, jarForm, type JarForm } from '../economyForms';
import JarFields from './JarFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateSavingsJar(channelId);

const form = ref<JarForm>(jarForm(null));
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  form.value = jarForm(null);
  error.value = undefined;
});

async function submit(): Promise<void> {
  if (form.value.name.trim() === '') {
    error.value = t('dashboard.economy.jars.dialog.nameRequired');

    return;
  }

  error.value = undefined;

  try {
    await create.mutateAsync({ ...jarChange(form.value), isOpen: true });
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
    :title="$t('dashboard.economy.jars.dialog.title')"
    :description="$t('dashboard.economy.jars.dialog.description')"
    :action="$t('dashboard.economy.jars.dialog.create')"
    :pending="create.isPending.value"
    :error="error"
    @submit="submit"
  >
    <JarFields v-model:form="form" />
  </FormDialog>
</template>
