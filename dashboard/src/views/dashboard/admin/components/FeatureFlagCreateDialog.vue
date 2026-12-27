<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new flag. No channel follows it yet, so it saves without the count of who it reaches.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveAdminFeatureFlag } from '@/api/adminFeatureFlags';
import FormDialog from '@/components/layout/FormDialog.vue';
import { errorText, fieldErrorLines } from '@/lib/errors';

import FeatureFlagFields from './FeatureFlagFields.vue';
import { flagForm, flagRequest, isRolloutValid, type FlagForm } from './featureFlagForm';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const save = useSaveAdminFeatureFlag();

const form = ref<FlagForm>(flagForm(null));
const error = ref<string | undefined>(undefined);
const ready = computed(() => form.value.key.trim() !== '' && isRolloutValid(form.value));
const notReady = computed<string | undefined>(() => {
  if (ready.value)
    return undefined;

  return form.value.key.trim() === ''
    ? t('common.off.fillIn')
    : t('common.off.fixFields');
});

watch(open, (shown) => {
  if (!shown) return;

  form.value = flagForm(null);
  error.value = undefined;
});

async function submit(): Promise<void> {
  error.value = undefined;

  try {
    await save.mutateAsync(flagRequest(form.value));
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="feature-flag"
    :title="$t('dashboard.admin.featureFlags.newFlag')"
    :description="$t('dashboard.admin.featureFlags.explain')"
    :action="$t('dashboard.admin.featureFlags.create')"
    :pending="save.isPending.value"
    :error="error"
    :disabled-reason="notReady"
    @submit="submit"
  >
    <FeatureFlagFields v-model:form="form" :saved="false" />
  </FormDialog>
</template>
