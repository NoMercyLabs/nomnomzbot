<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The limits of a reward, folded in one group. Shut, the group still says which limits are on.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import FoldedSection from '@/components/layout/FoldedSection.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { durationText } from '@/lib/time';

import { limitKeys, numberOf, type LimitKey, type RewardForm } from '../rewardForm';

const props = defineProps<{ startOpen: boolean }>();
const form = defineModel<RewardForm>('form', { required: true });

const { t, locale } = useI18n();
const open = ref(props.startOpen);

const summaryKeys = {
  maxPerStream: 'limitStream',
  maxPerUserPerStream: 'limitViewer',
  globalCooldownSeconds: 'limitCooldown',
  timerDurationSeconds: 'limitTimer',
} as const satisfies Record<LimitKey, string>;

const summary = computed<string>(() => {
  const parts = limitKeys
    .map((key) => ({ key, count: numberOf(form.value[key]) ?? 0 }))
    .filter(({ count }) => count > 0)
    .map(({ key, count }) =>
      t(`dashboard.channelPoints.rewards.dialog.${summaryKeys[key]}`, {
        count,
        length: durationText(count * 1000, locale.value),
      }));

  return parts.join(' · ') || t('dashboard.channelPoints.rewards.dialog.limitsNone');
});
</script>

<template>
  <FoldedSection
    v-model:open="open"
    name="limits"
    :title="$t('dashboard.channelPoints.rewards.dialog.limits')"
    :summary="summary"
  >
    <div class="grid grid-cols-1 gap-x-4 gap-y-3 md:grid-cols-2">
      <Field v-for="key in limitKeys" :key="key">
        <div class="flex items-center gap-1.5">
          <FieldLabel :for="`reward-${key}`">
            {{ $t(`dashboard.channelPoints.rewards.dialog.fields.${key}`) }}
          </FieldLabel>
          <FieldInfo>{{ $t(`dashboard.channelPoints.rewards.dialog.hints.${key}`) }}</FieldInfo>
        </div>
        <NumberInput
          :id="`reward-${key}`"
          v-model="form[key]"
          as-text
          optional
          :min="0"
          :data-field="key"
        />
      </Field>
    </div>
  </FoldedSection>
</template>
