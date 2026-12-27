<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The limits of a tier, one row each: change its number, remove it, or add one the tier does not have yet.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import Trash2 from '~icons/nnz/trash';

import IconAction from '@/components/layout/IconAction.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import {
  Field,
  FieldError,
  FieldInfo,
  FieldLabel,
} from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { sortedByText } from '@/lib/order';
import { limitedResources } from '@/views/dashboard/settings/resource-limits/limitedResources';

import { NO_LIMIT, wholeNumber, type LimitRow } from './tierForm';
import { useLimitName } from './useLimitName';

const rows = defineModel<LimitRow[]>({ required: true });

const { t } = useI18n();
const { limitName } = useLimitName();
const base = useId();

const free = computed(() => {
  const taken = new Set(rows.value.map((row) => row.limitKey));
  const choices = limitedResources
    .filter((limitKey) => !taken.has(limitKey))
    .map((limitKey) => ({ value: limitKey, label: limitName(limitKey) }));

  return sortedByText(choices, (choice) => choice.label);
});

function write(limitKey: string, typed: string | number): void {
  rows.value = rows.value.map((row) =>
    row.limitKey === limitKey
      ? { limitKey, typed }
      : row);
}

function remove(limitKey: string): void {
  rows.value = rows.value.filter((row) => row.limitKey !== limitKey);
}

function add(limitKey: string): void {
  rows.value = [...rows.value, { limitKey, typed: '' }];
}

function isWrong(row: LimitRow): boolean {
  return wholeNumber(row.typed, NO_LIMIT) === null;
}
</script>

<template>
  <Field
    v-for="row in rows"
    :key="row.limitKey"
    :data-tier-limit="row.limitKey"
  >
    <FieldLabel :for="`${base}-${row.limitKey}`">
      {{ limitName(row.limitKey) }}
      <FieldInfo>{{ t('dashboard.admin.billing.tiers.limitHelp') }}</FieldInfo>
    </FieldLabel>
    <div class="flex items-center gap-2">
      <Input
        :id="`${base}-${row.limitKey}`"
        type="number"
        inputmode="numeric"
        :min="NO_LIMIT"
        :model-value="row.typed"
        :aria-invalid="isWrong(row) ? 'true' : undefined"
        @update:model-value="(typed) => write(row.limitKey, typed)"
      />
      <IconAction
        data-tier-limit-remove
        :label="t('dashboard.admin.billing.tiers.limitRemove', { name: limitName(row.limitKey) })"
        @click="remove(row.limitKey)"
      >
        <Trash2 class="size-5" aria-hidden="true" />
      </IconAction>
    </div>
    <FieldError v-if="isWrong(row)">
      {{ t('dashboard.admin.billing.tiers.limitInvalid') }}
    </FieldError>
  </Field>
  <Field v-if="free.length > 0">
    <FieldLabel :for="`${base}-add`">{{ t('dashboard.admin.billing.tiers.limitAdd') }}</FieldLabel>
    <OptionSelect
      :id="`${base}-add`"
      model-value=""
      data-tier-limit-add
      :options="free"
      :placeholder="t('dashboard.admin.billing.tiers.limitPick')"
      @update:model-value="add"
    />
  </Field>
</template>
