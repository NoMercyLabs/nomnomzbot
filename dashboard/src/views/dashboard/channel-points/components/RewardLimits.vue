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

import ChevronDown from '~icons/nnz/chevron-down';

import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

import { limitKeys, numberOf, type LimitKey, type RewardForm } from '../rewardForm';

const props = defineProps<{ startOpen: boolean }>();
const form = defineModel<RewardForm>('form', { required: true });

const { t } = useI18n();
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
      t(`dashboard.channelPoints.rewards.dialog.${summaryKeys[key]}`, { count }));

  return parts.join(' · ') || t('dashboard.channelPoints.rewards.dialog.limitsNone');
});
</script>

<template>
  <Collapsible v-model:open="open" class="rounded-lg border border-border">
    <CollapsibleTrigger
      data-limits-trigger
      class="group flex w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-left text-sm"
    >
      <span class="font-medium">{{ $t('dashboard.channelPoints.rewards.dialog.limits') }}</span>
      <span class="ml-auto truncate text-muted-foreground">{{ summary }}</span>
      <ChevronDown
        data-limits-chevron
        class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
      />
    </CollapsibleTrigger>
    <CollapsibleContent>
      <div class="grid grid-cols-1 gap-x-4 gap-y-3 border-t border-border p-3 md:grid-cols-2">
        <Field v-for="key in limitKeys" :key="key">
          <div class="flex items-center gap-1.5">
            <FieldLabel :for="`reward-${key}`">
              {{ $t(`dashboard.channelPoints.rewards.dialog.fields.${key}`) }}
            </FieldLabel>
            <FieldInfo>{{ $t(`dashboard.channelPoints.rewards.dialog.hints.${key}`) }}</FieldInfo>
          </div>
          <Input
            :id="`reward-${key}`"
            v-model="form[key]"
            type="number"
            min="0"
            inputmode="numeric"
            :data-field="key"
          />
        </Field>
      </div>
    </CollapsibleContent>
  </Collapsible>
</template>
