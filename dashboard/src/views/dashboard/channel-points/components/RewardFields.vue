<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a reward, the same in the new-reward dialog and in the editor beside the list.
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { ColorPicker } from '@/components/ui/color-picker';
import { Field, FieldCount, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';

import type { RewardForm } from '../rewardForm';
import RewardLimits from './RewardLimits.vue';
import { PROMPT_MAX, RESPONSE_MAX, TITLE_MAX } from './rewardLimits';

// locked: another app made the reward, so nothing here can change. limitsOpen: the limits start unfolded.
defineProps<{ locked?: boolean; limitsOpen?: boolean }>();
const form = defineModel<RewardForm>('form', { required: true });

const flags = ['isUserInputRequired', 'autoAccept', 'isPaused'] as const satisfies (keyof RewardForm)[];
</script>

<template>
  <!-- The columns follow the width of the form, not of the window: beside the list it is narrow on a laptop too. -->
  <div class="@container"><div class="grid grid-cols-1 gap-x-4 gap-y-6 @md:grid-cols-3">
    <Field class="@md:col-span-2">
      <div class="flex items-center gap-1.5">
        <FieldLabel for="reward-title">
          {{ $t('dashboard.channelPoints.rewards.dialog.fields.title') }}
        </FieldLabel>
        <FieldInfo>{{ $t('dashboard.channelPoints.rewards.dialog.hints.title') }}</FieldInfo>
        <FieldCount :value="form.title" :max="TITLE_MAX" />
      </div>
      <Input
        id="reward-title"
        v-model="form.title"
        required
        :maxlength="TITLE_MAX"
        data-field="title"
        autocomplete="off"
      />
    </Field>

    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="reward-cost">
          {{ $t('dashboard.channelPoints.rewards.dialog.fields.cost') }}
        </FieldLabel>
        <FieldInfo>{{ $t('dashboard.channelPoints.rewards.dialog.hints.cost') }}</FieldInfo>
      </div>
      <NumberInput
        id="reward-cost"
        v-model="form.cost"
        as-text
        :min="1"
        data-field="cost"
      />
    </Field>

    <Field class="@md:col-span-3">
      <div class="flex items-center gap-1.5">
        <FieldLabel for="reward-prompt">
          {{ $t('dashboard.channelPoints.rewards.dialog.fields.prompt') }}
        </FieldLabel>
        <FieldInfo>{{ $t('dashboard.channelPoints.rewards.dialog.hints.prompt') }}</FieldInfo>
        <FieldCount :value="form.prompt" :max="PROMPT_MAX" />
      </div>
      <Textarea
        id="reward-prompt"
        v-model="form.prompt"
        :maxlength="PROMPT_MAX"
        rows="2"
        class="min-h-0"
        data-field="prompt"
      />
    </Field>

    <Field v-for="flag in flags" :key="flag">
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`reward-${flag}`">
          {{ $t(`dashboard.channelPoints.rewards.dialog.fields.${flag}`) }}
        </FieldLabel>
        <FieldInfo>{{ $t(`dashboard.channelPoints.rewards.dialog.hints.${flag}`) }}</FieldInfo>
      </div>
      <div class="flex h-9 items-center">
        <GatedSwitch
          :id="`reward-${flag}`"
          v-model="form[flag]"
          waits
          action="reward:manage"
          :data-field="flag"
          :disabled="locked"
        />
      </div>
    </Field>

    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="reward-backgroundColor">
          {{ $t('dashboard.channelPoints.rewards.dialog.fields.backgroundColor') }}
        </FieldLabel>
        <FieldInfo>
          {{ $t('dashboard.channelPoints.rewards.dialog.hints.backgroundColor') }}
        </FieldInfo>
      </div>
      <ColorPicker
        id="reward-backgroundColor"
        v-model="form.backgroundColor"
        data-field="backgroundColor"
        placeholder="#9146FF"
        :label="$t('dashboard.channelPoints.rewards.dialog.fields.backgroundColor')"
        :disabled="locked"
      />
    </Field>

    <!-- The reaction comes after the reward's own settings: its action settings can grow long. -->
    <div class="@md:col-span-3">
      <ReplyModeField
        v-model:mode="form.mode"
        v-model:target="form.target"
        :new-pipeline-name="form.title"
        :disabled="locked"
      >
        <TemplateField
          id="reward-response"
          v-model="form.response"
          context="eventResponse"
          event-type="channel.channel_points_custom_reward_redemption.add"
          data-field="response"
          :rows="1"
          :maxlength="RESPONSE_MAX"
          :label="$t('dashboard.channelPoints.rewards.dialog.fields.response')"
          :help="$t('dashboard.channelPoints.rewards.dialog.hints.response')"
          :disabled="locked"
        />
        <!-- Where the typed reply goes belongs to the simple reply; a pipeline sends through its own step. -->
        <ReplyDeliveryField v-model="form.delivery" :disabled="locked" />
      </ReplyModeField>
    </div>
  </div></div>
  <RewardLimits v-model:form="form" :start-open="limitsOpen" />
</template>
