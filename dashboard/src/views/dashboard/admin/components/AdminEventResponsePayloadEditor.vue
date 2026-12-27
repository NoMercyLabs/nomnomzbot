<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// An event response definition's draft with the fields of the channel's event response editor: the line the bot
// posts, what answers (a chat message, the overlay, a pipeline or nothing) and the Enabled switch. The event is
// the fixed key of the row. Save keeps the whole payload as a new version and is the one primary action; Edit JSON
// is the raw fallback.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useEventPresets } from '@/api/eventResponses';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';

import {
  eventResponseWords,
  responseTypes,
  writeEventResponsePayload,
  type EventResponsePayload,
  type ResponseType,
} from './eventResponsePayload';
import AdminPayloadDialog from './AdminPayloadDialog.vue';
import { usePayloadDraft, type KeepPayload } from './usePayloadDraft';

const props = defineProps<{
  title: string;
  payload: EventResponsePayload;
  keep: KeepPayload;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the draft over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const { t } = useI18n();
const eventName = useEventName();
const { channelId } = useCurrentChannel();
const presets = useEventPresets(channelId);

const responseType = ref<ResponseType>(props.payload.responseType);
const text = ref(props.payload.message);
const enabled = ref(props.payload.isEnabled);

const wordsReady = ref(false);
const payloadDraft = usePayloadDraft({ json: currentJson, keep: props.keep });

void ensureWords(eventResponseWords).then(() => {
  wordsReady.value = true;
});

const variables = computed(() => {
  const preset = presets.data.value?.find((item) => item.eventType === props.payload.eventType);
  const names = (preset?.variables ?? []).map((name) => `{${name}}`).join(' ');

  return names === ''
    ? undefined
    : t('dashboard.eventResponses.editor.variables', { names });
});

function currentJson(): string {
  return writeEventResponsePayload({
    eventType: props.payload.eventType,
    responseType: responseType.value,
    message: text.value,
    metadata: props.payload.metadata,
    isEnabled: enabled.value,
  });
}
</script>

<template>
  <AdminPayloadDialog
    data-event-response-payload-editor
    class="sm:max-w-xl"
    hook="event-response"
    :title="title"
    :description="$t('dashboard.admin.content.eventResponseEditor.description')"
    :edit-json-text="$t('dashboard.admin.content.eventResponseEditor.editJson')"
    :ready="wordsReady"
    :draft="payloadDraft"
    @edit-json="(payloadJson, savedJson) => emit('editJson', payloadJson, savedJson)"
    @close="emit('close')"
  >
      <div class="flex flex-col gap-5">
        <p class="text-sm text-muted-foreground">
          {{ $t("dashboard.admin.content.eventResponseEditor.event") }}
          <span class="font-medium text-foreground">{{ eventName(payload.eventType) }}</span>
        </p>

        <Field>
          <FieldLabel>{{ $t("dashboard.admin.content.eventResponseEditor.responseType") }}</FieldLabel>
          <Select v-model="responseType">
            <SelectTrigger
              :aria-label="$t('dashboard.admin.content.eventResponseEditor.responseType')"
              class="w-full"
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="type in responseTypes" :key="type" :value="type">
                {{ $t(`dashboard.admin.content.eventResponseEditor.types.${type}`) }}
              </SelectItem>
            </SelectContent>
          </Select>
        </Field>

        <TemplateField
          v-model="text"
          :label="$t('dashboard.eventResponses.editor.message')"
          :help="variables"
          :panel="false"
          context="eventResponse"
          :maxlength="500"
          :event-type="payload.eventType"
        />

        <LabeledSwitch
          v-model="enabled"
          :label="$t('dashboard.admin.content.eventResponseEditor.enabled')"
        />
      </div>
  </AdminPayloadDialog>
</template>
