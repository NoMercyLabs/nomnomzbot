<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Add an earning rule. It picks a source that has no rule yet, because the bot keeps one rule per source.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveEarningRule } from '@/api/economy';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';
import { sortedByText } from '@/lib/order';

const sources = [
  'ChatMessage',
  'WatchTime',
  'Follow',
  'Subscription',
  'GiftSubscription',
  'Cheer',
  'Raid',
  'Supporter',
] as const;

const props = defineProps<{ usedSources: readonly string[] }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveEarningRule(channelId);

const freeSources = computed<string[]>(() =>
  sortedByText(
    sources.filter((source: string): boolean => !props.usedSources.includes(source)),
    (source) =>
      t(`dashboard.economy.sources.${source}`),
  ),
);

const source = ref('');
const rate = ref(1);
const window = ref<number | ''>('');
const error = ref<string | undefined>(undefined);

watch(
  open,
  (isOpen: boolean): void => {
    if (!isOpen) return;

    source.value = freeSources.value[0] ?? '';
    rate.value = 1;
    window.value = '';
    error.value = undefined;
  },
  { immediate: true },
);

async function submit(): Promise<void> {
  if (source.value === '') {
    error.value = t('dashboard.economy.rules.dialog.sourceRequired');

    return;
  }

  error.value = undefined;

  try {
    await save.mutateAsync({
      source: source.value,
      isEnabled: true,
      rate: rate.value,
      unitWindowSeconds: window.value === ''
        ? null
        : window.value,
      perWindowCap: null,
      perStreamCap: null,
      minRoleLevel: null,
      bonusConfig: null,
    });
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');

    return;
  }

  open.value = false;
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.economy.rules.dialog.newTitle')"
    :description="$t('dashboard.economy.rules.dialog.description')"
    :action="$t('dashboard.economy.rules.dialog.save')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.rules.dialog.source') }}</FieldLabel>
      <Select v-model="source">
        <SelectTrigger :aria-label="$t('dashboard.economy.rules.dialog.source')" class="w-full">
          <SelectValue :placeholder="$t('dashboard.economy.rules.dialog.sourceNone')" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="item in freeSources" :key="item" :value="item">
            {{ $t(`dashboard.economy.sources.${item}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field>
      <FieldLabel for="rule-rate">{{ $t('dashboard.economy.rules.dialog.rate') }}</FieldLabel>
      <Input
        id="rule-rate"
        v-model.number="rate"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.rules.dialog.rate')"
      />
    </Field>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="rule-window">{{ $t('dashboard.economy.rules.dialog.window') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.rules.dialog.windowHelp') }}</FieldInfo>
      </div>
      <Input
        id="rule-window"
        v-model.number="window"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.rules.dialog.window')"
      />
    </Field>
  </FormDialog>
</template>
