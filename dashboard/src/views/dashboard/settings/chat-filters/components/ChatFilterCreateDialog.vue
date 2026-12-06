<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new chat filter. It starts on, unless the switch in the head is turned off first.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveChatFilter } from '@/api/chatFilters';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { problems, toDraft, toRequest, type ChatFilterDraft } from '../chatFilterDraft';
import ChatFilterFields from './ChatFilterFields.vue';
import ChatFilterTry from './ChatFilterTry.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveChatFilter(channelId);

const draft = ref<ChatFilterDraft>(toDraft(null));
const enabled = ref(true);
const tried = ref(false);
const error = ref<string | undefined>(undefined);

watch(open, (shown) => {
  if (!shown) return;

  draft.value = toDraft(null);
  enabled.value = true;
  tried.value = false;
  error.value = undefined;
});

async function submit(): Promise<void> {
  tried.value = true;
  error.value = undefined;

  if (problems(draft.value).length > 0) return;

  try {
    await save.mutateAsync({ existing: null, request: toRequest(draft.value, enabled.value) });
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="chat-filter"
    :title="$t('dashboard.settings.chatFilters.newTitle')"
    :description="$t('dashboard.settings.chatFilters.explain')"
    :action="$t('dashboard.settings.chatFilters.create')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <template #header-action>
      <LabeledSwitch
        v-model="enabled"
        data-field="isEnabled"
        :label="$t('dashboard.settings.chatFilters.fields.enabled')"
      />
    </template>
    <ChatFilterFields v-model:draft="draft" :marked="tried" />
    <ChatFilterTry :draft="draft" />
  </FormDialog>
</template>
