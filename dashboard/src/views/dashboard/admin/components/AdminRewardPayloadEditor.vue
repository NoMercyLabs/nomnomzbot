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
// A reward definition's draft with the fields of the channel's reward editor: the name, the cost, the description,
// the color, the chat reply, the limits and the switches. Save keeps the whole payload as a new version and is the
// one primary action; Edit JSON is the raw fallback.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { ColorPicker } from '@/components/ui/color-picker';
import { Field, FieldCount, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { ensureWords } from '@/i18n';

import {
  limitKeys,
  rewardLimits,
  rewardPayloadProblem,
  rewardWords,
  writeRewardPayload,
  type LimitKey,
  type RewardPayload,
} from './rewardPayload';
import AdminPayloadDialog from './AdminPayloadDialog.vue';
import { usePayloadDraft, type KeepPayload } from './usePayloadDraft';

const props = defineProps<{
  title: string;
  payload: RewardPayload;
  keep: KeepPayload;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the draft over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const { t } = useI18n();

const draft = ref<RewardPayload>({ ...props.payload });

const wordsReady = ref(false);

void ensureWords(rewardWords).then(() => {
  wordsReady.value = true;
});

const problem = computed(() => rewardPayloadProblem(draft.value));
const problemText = computed(() => {
  const found = problem.value;

  if (found === null)
    return '';

  const names = {
    title: { key: 'title', max: rewardLimits.titleMax },
    prompt: { key: 'prompt', max: rewardLimits.promptMax },
    response: { key: 'response', max: rewardLimits.responseMax },
  } as const;

  if (found === 'title' || found === 'prompt' || found === 'response')
    return t(`dashboard.admin.content.rewardEditor.problem.${names[found].key}`, { max: names[found].max });

  if (found === 'cost' || found === 'color')
    return t(`dashboard.admin.content.rewardEditor.problem.${found}`);

  return t('dashboard.admin.content.rewardEditor.problem.limit', {
    cooldown: rewardLimits.cooldownMax,
    timer: rewardLimits.timerMax,
  });
});

// A number field hands over a number, the draft keeps the text so a blank field stays blank.
function setNumber(key: 'cost' | LimitKey, value: string | number): void {
  draft.value[key] = String(value);
}

function currentJson(): string {
  return writeRewardPayload(draft.value);
}

const payloadDraft = usePayloadDraft({
  json: currentJson,
  keep: props.keep,
  blocked: () => problem.value !== null,
});
</script>

<template>
  <AdminPayloadDialog
    data-reward-payload-editor
    class="sm:max-w-2xl"
    hook="reward"
    :title="title"
    :description="$t('dashboard.admin.content.rewardEditor.description')"
    :edit-json-text="$t('dashboard.admin.content.rewardEditor.editJson')"
    :ready="wordsReady"
    :draft="payloadDraft"
    @edit-json="(payloadJson, savedJson) => emit('editJson', payloadJson, savedJson)"
    @close="emit('close')"
  >
      <div class="flex flex-col gap-5">
        <div class="grid grid-cols-1 gap-x-4 gap-y-5 md:grid-cols-3">
          <Field class="md:col-span-2">
            <div class="flex items-center gap-1.5">
              <FieldLabel for="reward-title">{{
                $t("dashboard.channelPoints.rewards.dialog.fields.title")
              }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.channelPoints.rewards.dialog.hints.title") }}</FieldInfo>
              <FieldCount :value="draft.title" :max="rewardLimits.titleMax" />
            </div>
            <Input
              id="reward-title"
              v-model="draft.title"
              :maxlength="rewardLimits.titleMax"
              autocomplete="off"
            />
          </Field>

          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="reward-cost">{{
                $t("dashboard.channelPoints.rewards.dialog.fields.cost")
              }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.channelPoints.rewards.dialog.hints.cost") }}</FieldInfo>
            </div>
            <Input
              id="reward-cost"
              :model-value="draft.cost"
              type="number"
              min="1"
              inputmode="numeric"
              :aria-invalid="problem === 'cost'"
              @update:model-value="setNumber('cost', $event)"
            />
          </Field>

          <Field class="md:col-span-3">
            <div class="flex items-center gap-1.5">
              <FieldLabel for="reward-prompt">{{
                $t("dashboard.channelPoints.rewards.dialog.fields.prompt")
              }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.channelPoints.rewards.dialog.hints.prompt") }}</FieldInfo>
              <FieldCount :value="draft.prompt" :max="rewardLimits.promptMax" />
            </div>
            <Textarea
              id="reward-prompt"
              v-model="draft.prompt"
              :maxlength="rewardLimits.promptMax"
              rows="2"
              class="min-h-0"
            />
          </Field>

          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="reward-backgroundColor">{{
                $t("dashboard.channelPoints.rewards.dialog.fields.backgroundColor")
              }}</FieldLabel>
              <FieldInfo>{{
                $t("dashboard.channelPoints.rewards.dialog.hints.backgroundColor")
              }}</FieldInfo>
            </div>
            <ColorPicker
              id="reward-backgroundColor"
              v-model="draft.backgroundColor"
              placeholder="#9146FF"
              :label="$t('dashboard.channelPoints.rewards.dialog.fields.backgroundColor')"
            />
          </Field>

          <div class="md:col-span-2">
            <TemplateField
              id="reward-response"
              v-model="draft.response"
              context="eventResponse"
              event-type="channel.channel_points_custom_reward_redemption.add"
              :rows="1"
              :panel="false"
              :label="$t('dashboard.channelPoints.rewards.dialog.fields.response')"
              :help="$t('dashboard.channelPoints.rewards.dialog.hints.response')"
            />
          </div>
        </div>

        <div class="grid gap-3">
          <p class="text-sm font-medium">{{ $t("dashboard.admin.content.rewardEditor.limits") }}</p>
          <div class="grid grid-cols-1 gap-x-4 gap-y-3 md:grid-cols-2">
            <Field v-for="key in limitKeys" :key="key">
              <div class="flex items-center gap-1.5">
                <FieldLabel :for="`reward-${key}`">{{
                  $t(`dashboard.channelPoints.rewards.dialog.fields.${key}`)
                }}</FieldLabel>
                <FieldInfo>{{ $t(`dashboard.channelPoints.rewards.dialog.hints.${key}`) }}</FieldInfo>
              </div>
              <Input
                :id="`reward-${key}`"
                :model-value="draft[key]"
                type="number"
                min="1"
                inputmode="numeric"
                @update:model-value="setNumber(key, $event)"
              />
            </Field>
          </div>
        </div>

        <div class="flex flex-wrap gap-x-8 gap-y-3">
          <LabeledSwitch
            v-model="draft.isUserInputRequired"
            :label="$t('dashboard.channelPoints.rewards.dialog.fields.isUserInputRequired')"
            :help="$t('dashboard.channelPoints.rewards.dialog.hints.isUserInputRequired')"
          />
          <LabeledSwitch
            v-model="draft.speaksViaTts"
            :label="$t('dashboard.admin.content.rewardEditor.speaksViaTts')"
            :help="$t('dashboard.admin.content.rewardEditor.speaksViaTtsHelp')"
          />
        </div>

        <InlineNotice v-if="problemText" data-reward-problem tone="error" compact>
          {{ problemText }}
        </InlineNotice>
      </div>
  </AdminPayloadDialog>
</template>
