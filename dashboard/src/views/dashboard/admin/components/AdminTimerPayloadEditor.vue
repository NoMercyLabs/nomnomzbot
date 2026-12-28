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
// A timer definition's draft with the fields of the channel's timer editor: the name, the lines it posts, how often
// and how busy chat must be, and the Post once and Enabled switches. Save keeps the whole payload as a new version
// and is the one primary action; Edit JSON is the raw fallback.
import { ref } from 'vue';

import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { ensureWords } from '@/i18n';
import {
  defaultChatLines,
  defaultMinutes,
  timerLimits,
} from '@/views/dashboard/timers/components/timerDraft';

import AdminPayloadDialog from './AdminPayloadDialog.vue';
import {
  timerPayloadProblem,
  timerWords,
  writeTimerPayload,
  type TimerPayload,
} from './timerPayload';
import { usePayloadDraft, type KeepPayload } from './usePayloadDraft';

const props = defineProps<{
  title: string;
  payload: TimerPayload;
  keep: KeepPayload;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the draft over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const draft = ref<TimerPayload>({ ...props.payload });

const wordsReady = ref(false);

void ensureWords(timerWords).then(() => {
  wordsReady.value = true;
});

function currentJson(): string {
  return writeTimerPayload(draft.value);
}

const payloadDraft = usePayloadDraft({
  json: currentJson,
  keep: props.keep,
  blocked: () => timerPayloadProblem(draft.value) !== null,
});
</script>

<template>
  <AdminPayloadDialog
    data-timer-payload-editor
    class="sm:max-w-xl"
    hook="timer"
    :title="title"
    :description="$t('dashboard.admin.content.timerEditor.description')"
    :edit-json-text="$t('dashboard.admin.content.timerEditor.editJson')"
    :ready="wordsReady"
    :draft="payloadDraft"
    fields-say-why
    @edit-json="(payloadJson, savedJson) => emit('editJson', payloadJson, savedJson)"
    @close="emit('close')"
  >
      <div class="flex flex-col gap-5">
        <Field>
          <FieldLabel for="timer-name">{{ $t("dashboard.timers.editor.name") }}</FieldLabel>
          <Input
            id="timer-name"
            v-model="draft.name"
            required
            autocomplete="off"
            :aria-label="$t('dashboard.timers.editor.name')"
          />
        </Field>

        <TemplateField
          id="timer-messages"
          v-model="draft.messages"
          context="timer"
          :rows="4"
          :panel="false"
          :label="$t('dashboard.timers.editor.messages')"
          :help="$t('dashboard.timers.editor.messagesHelp')"
          :placeholder="$t('dashboard.timers.editor.messagesPlaceholder')"
        />

        <div class="grid gap-4 md:grid-cols-2">
          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="timer-interval">{{
                $t("dashboard.timers.editor.interval")
              }}</FieldLabel>
              <FieldInfo>{{
                $t("dashboard.timers.editor.intervalHelp", { minutes: defaultMinutes })
              }}</FieldInfo>
            </div>
            <NumberInput
              id="timer-interval"
              v-model="draft.intervalMinutes"
              :min="timerLimits.minMinutes"
              :max="timerLimits.maxMinutes"
              :aria-label="$t('dashboard.timers.editor.interval')"
            />
          </Field>

          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="timer-activity">{{
                $t("dashboard.timers.editor.activity")
              }}</FieldLabel>
              <FieldInfo>{{
                $t("dashboard.timers.editor.activityHelp", { lines: defaultChatLines })
              }}</FieldInfo>
            </div>
            <NumberInput
              id="timer-activity"
              v-model="draft.minChatActivity"
              :min="0"
              :max="timerLimits.maxActivity"
              :aria-label="$t('dashboard.timers.editor.activity')"
            />
          </Field>
        </div>

        <div class="flex flex-wrap gap-x-8 gap-y-3">
          <LabeledSwitch
            v-model="draft.fireOnce"
            waits
            :label="$t('dashboard.timers.editor.once')"
            :help="$t('dashboard.timers.editor.onceHelp')"
          />
          <LabeledSwitch
            v-model="draft.isEnabled"
            waits
            :label="$t('dashboard.timers.editor.enabled')"
            :help="$t('dashboard.timers.editor.enabledHelp')"
          />
        </div>
      </div>
  </AdminPayloadDialog>
</template>
