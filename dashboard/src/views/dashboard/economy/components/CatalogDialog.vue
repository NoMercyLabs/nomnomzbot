<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Add a store item. The effect kind is chosen here; the bot does not let it change afterwards.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateCatalogItem } from '@/api/economy';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { catalogChange, catalogForm, type CatalogForm } from '../economyForms';
import CatalogFields from './CatalogFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateCatalogItem(channelId);

const form = ref<CatalogForm>(catalogForm(null));
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  form.value = catalogForm(null);
  error.value = undefined;
});

function problem(): string | undefined {
  if (form.value.name.trim() === '')
    return t('dashboard.economy.catalog.dialog.nameRequired');

  return form.value.sinkType.trim() === ''
    ? t('dashboard.economy.catalog.dialog.sinkRequired')
    : undefined;
}

async function submit(): Promise<void> {
  error.value = problem();

  if (error.value !== undefined) return;

  try {
    await create.mutateAsync({
      ...catalogChange(form.value, null),
      sinkType: form.value.sinkType.trim(),
      isEnabled: true,
    });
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
    :title="$t('dashboard.economy.catalog.dialog.newTitle')"
    :description="$t('dashboard.economy.catalog.dialog.description')"
    :action="$t('dashboard.economy.catalog.dialog.save')"
    :pending="create.isPending.value"
    :error="error"
    @submit="submit"
  >
    <CatalogFields v-model:form="form" />
  </FormDialog>
</template>
