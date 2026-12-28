<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new inbound webhook. The fields still needed are named, so a disabled button explains itself.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveInboundWebhook } from '@/api/webhooks';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { inboundDraft, inboundForm, missingFields, type InboundForm } from '../inboundForm';
import InboundFields from './InboundFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveInboundWebhook(channelId);

const form = ref<InboundForm>(inboundForm(null));
const error = ref<string | undefined>(undefined);
const missing = computed<string>(() =>
  missingFields(form.value, false)
    .map((field) => t(`dashboard.settings.webhooks.inbound.${field}`))
    .join(', '));

watch(open, (shown) => {
  if (!shown) return;

  form.value = inboundForm(null);
  error.value = undefined;
});

async function submit(): Promise<void> {
  error.value = undefined;

  try {
    await save.mutateAsync({ id: null, draft: inboundDraft(form.value, null) });
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="inbound-webhook"
    :title="$t('dashboard.settings.webhooks.inbound.createTitle')"
    :description="$t('dashboard.settings.webhooks.inbound.formDescription')"
    :action="$t('dashboard.settings.webhooks.inbound.create')"
    :pending="save.isPending.value"
    :error="error"
    :disabled-reason="missing === '' ? undefined : $t('common.off.fillIn')"
    @submit="submit"
  >
    <InboundFields v-model:form="form" :saved="false" />
    <p v-if="missing" data-missing class="text-sm text-muted-foreground">
      {{ $t("dashboard.settings.webhooks.inbound.missing", { fields: missing }) }}
    </p>
  </FormDialog>
</template>
