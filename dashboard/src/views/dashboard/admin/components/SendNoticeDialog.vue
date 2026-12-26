<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A notice from the operator to the dashboard of one channel: plain text, line breaks kept, never in chat.
// A failed send leaves the dialog open with the typed text.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useSendOperatorNotice } from '@/api/adminNotices';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldCount, FieldError, FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { errorText } from '@/lib/errors';

const TEXT_MAX = 500;

const props = defineProps<{ channelId: string; channelName: string }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const notice = useSendOperatorNotice();

const text = ref('');
const tried = ref(false);
const failure = ref<string | undefined>(undefined);

const trimmed = computed(() => text.value.trim());
const missing = computed(() => tried.value && trimmed.value === '');

watch(open, (isOpen: boolean) => {
  if (!isOpen) return;

  text.value = '';
  tried.value = false;
  failure.value = undefined;
});

async function send(): Promise<void> {
  tried.value = true;

  if (trimmed.value === '' || notice.isPending.value) return;

  failure.value = undefined;

  try {
    await notice.mutateAsync({ broadcasterId: props.channelId, text: trimmed.value });
    toast.success(t('dashboard.admin.notices.sent', { channel: props.channelName }));
    open.value = false;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-send-notice-dialog
    :title="t('dashboard.admin.notices.dialogTitle', { channel: channelName })"
    :description="t('dashboard.admin.notices.dialogDescription')"
    :action="t('dashboard.admin.notices.action')"
    :pending="notice.isPending.value"
    :error="failure"
    @submit="send"
  >
    <Field :data-invalid="missing ? true : undefined">
      <div class="flex items-center gap-1.5">
        <FieldLabel for="send-notice-text">{{ t('dashboard.admin.notices.text') }}</FieldLabel>
        <FieldCount :value="text" :max="TEXT_MAX" />
      </div>
      <Textarea
        id="send-notice-text"
        v-model="text"
        data-send-notice-text
        class="min-h-32"
        :maxlength="TEXT_MAX"
        :aria-invalid="missing ? true : undefined"
        @keydown.enter.ctrl.prevent="send"
      />
      <FieldError v-if="missing">{{ t('dashboard.admin.notices.textNeeded') }}</FieldError>
    </Field>
  </FormDialog>
</template>
