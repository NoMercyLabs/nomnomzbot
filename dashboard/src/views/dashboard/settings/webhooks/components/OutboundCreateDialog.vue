<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new outbound webhook. The bot answers with its signing secret, which the page shows once.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveOutboundWebhook } from '@/api/webhooks';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { badHeaderLine, outboundDraft, outboundForm, type OutboundForm } from '../outboundForm';
import OutboundFields from './OutboundFields.vue';

const emit = defineEmits<{ secret: [secret: string | null] }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveOutboundWebhook(channelId);

const form = ref<OutboundForm>(outboundForm(null));
const error = ref<string | undefined>(undefined);
const blocked = computed(() => badHeaderLine(form.value) !== undefined);

watch(open, (shown) => {
  if (!shown) return;

  form.value = outboundForm(null);
  error.value = undefined;
});

async function submit(): Promise<void> {
  error.value = undefined;

  try {
    const draft = outboundDraft(form.value, null, true);

    emit('secret', await save.mutateAsync({ id: null, draft }));
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="outbound-webhook"
    :title="$t('dashboard.settings.webhooks.outbound.createTitle')"
    :description="$t('dashboard.settings.webhooks.outbound.formDescription')"
    :action="$t('dashboard.settings.webhooks.outbound.create')"
    :pending="save.isPending.value"
    :error="error"
    :disabled-reason="blocked ? $t('common.off.fixFields') : undefined"
    @submit="submit"
  >
    <OutboundFields v-model:form="form" :saved="false" />
  </FormDialog>
</template>
