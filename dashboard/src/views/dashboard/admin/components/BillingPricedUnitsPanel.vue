<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Priced units: what a metered unit costs per batch. Authoring a unit key that exists replaces its price.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useAuthorPricedUnit,
  useBillingPricedUnits,
  type AuthorPricedUnitRequest,
  type PricedUnit,
} from '@/api/adminBilling';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { centsAsMoney } from '@/lib/money';
import { sortedByText } from '@/lib/order';
import { humanize } from '@/lib/text';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';

import { wholeNumber } from './tierForm';

const {
  t,
  te,
  n,
  locale,
} = useI18n();
const { can } = usePlatformCan();

const units = useBillingPricedUnits();
const state = usePanelState(units, (list) =>
  list.length === 0);
const author = useAuthorPricedUnit();

const open = ref(false);
const unitKey = ref('');
const currency = ref('USD');
const price = ref<string | number>('');
const batchSize = ref<string | number>('1');

const asking = ref(false);
// The unit as the list held it when the question opened: a save reloads the list before the question closes.
const existing = ref<PricedUnit | undefined>(undefined);

const rows = computed<PricedUnit[]>(() => units.data.value ?? []);

// Without the list the question cannot tell a first price from a changed one.
const listLoaded = computed<boolean>(() => units.data.value !== undefined);

// What the bot meters and a price can stand on: ScriptExecutionMeter.cs and PricedUnitKeys. No endpoint lists them.
const meteredUnits = ['sandbox_exec_ms', 'tts_characters'] as const satisfies readonly string[];

// A stored unit the dashboard has no name for shows its key in readable words.
function unitName(key: string): string {
  const words = `dashboard.admin.billing.units.names.${key}`;

  return te(words)
    ? t(words)
    : humanize(key);
}

const unitChoices = computed<Choice[]>(() => {
  const keys = new Set<string>(meteredUnits);

  for (const unit of rows.value) {
    keys.add(unit.unitKey);
  }

  const choices = [...keys].map((key) => ({ value: key, label: unitName(key) }));

  return sortedByText(choices, (choice) => choice.label);
});

const currencyChoices = computed<Choice[]>(() => {
  const names = new Intl.DisplayNames([locale.value], { type: 'currency' });
  // The stored code stays in the list, also when this browser does not know it.
  const codes = new Set<string>(Intl.supportedValuesOf('currency')).add(currency.value);
  const choices = [...codes].map((code) => ({ value: code, label: `${code} ${names.of(code) ?? ''}`.trim() }));

  return sortedByText(choices, (choice) => choice.label);
});

// A unit that has a price opens with that price, so a new price never changes its currency by accident.
function pickUnit(key: string): void {
  const stored = rows.value.find((unit) => unit.unitKey === key);

  unitKey.value = key;

  if (stored === undefined) return;

  currency.value = stored.currency;
  price.value = stored.priceMinorUnitsPerBatch;
  batchSize.value = stored.batchSize;
}

// The price as the server takes it, or null while a field is empty or wrong.
const typed = computed<AuthorPricedUnitRequest | null>(() => {
  const minorUnits = wholeNumber(price.value, 0);
  const batch = wholeNumber(batchSize.value, 1);

  if (unitKey.value === '' || minorUnits === null || batch === null)
    return null;

  return {
    unitKey: unitKey.value,
    currency: currency.value,
    priceMinorUnitsPerBatch: minorUnits,
    batchSize: batch,
  };
});

function priceText(unit: AuthorPricedUnitRequest): string {
  const money = centsAsMoney(unit.priceMinorUnitsPerBatch, unit.currency, locale.value);
  const batch = Number(unit.batchSize);

  return t('dashboard.admin.billing.units.price', { price: money, batch: n(batch) });
}

const consequences = computed<string[]>(() => {
  if (typed.value === null)
    return [];

  const to = priceText(typed.value);

  if (existing.value === undefined)
    return [t('dashboard.admin.billing.units.firstPrice', { price: to })];

  return [t('dashboard.admin.billing.priceChange', { from: priceText(existing.value), to })];
});

function openForm(): void {
  unitKey.value = '';
  currency.value = 'USD';
  price.value = '';
  batchSize.value = '1';
  open.value = true;
}

function submit(): void {
  const name = typed.value?.unitKey;

  if (name === undefined) return;

  existing.value = rows.value.find((unit) => unit.unitKey === name);
  asking.value = true;
}

// The question shows a refusal itself and stays open.
function confirmSave(): void {
  if (typed.value === null) return;

  author.mutate(typed.value, {
    onSuccess: () => {
      asking.value = false;
      open.value = false;
    },
  });
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.admin.billing.units.title')"
    :state="state"
    :error="units.error.value"
    :empty-text="t('dashboard.admin.billing.units.empty')"
    :error-text="t('dashboard.admin.billing.units.error')"
    @retry="units.refetch()"
  >
    <template #actions>
      <Button v-if="can('billing:write') && listLoaded"
              variant="outline"
              size="sm"
              data-unit-new
              @click="openForm"
      >
        {{ t("dashboard.admin.billing.units.new") }}
      </Button>
    </template>
    <RowGroup>
      <SummaryRow
        v-for="unit in rows"
        :key="unit.id"
        data-unit-row
        :title="unitName(unit.unitKey)"
        :detail="priceText(unit)"
      />
    </RowGroup>
  </PanelCard>
  <FormDialog
    v-if="can('billing:write')"
    v-model:open="open"
    data-unit-form
    :title="t('dashboard.admin.billing.units.new')"
    :action="t('dashboard.admin.billing.tiers.continue')"
    :pending="author.isPending.value"
    @submit="submit"
  >
    <Field :error="unitKey === '' ? t('common.wrong.required') : undefined">
      <FieldLabel for="unit-key">{{ t('dashboard.admin.billing.units.key') }}</FieldLabel>
      <OptionSelect
        id="unit-key"
        :model-value="unitKey"
        data-unit-key
        :options="unitChoices"
        :placeholder="t('dashboard.admin.billing.units.pick')"
        @update:model-value="pickUnit"
      />
    </Field>
    <Field>
      <FieldLabel for="unit-currency">{{ t('dashboard.admin.billing.units.currency') }}</FieldLabel>
      <OptionSelect
        id="unit-currency"
        v-model="currency"
        searchable
        data-unit-currency
        :options="currencyChoices"
        :search-placeholder="t('dashboard.admin.billing.units.currencySearch')"
        :empty-text="t('dashboard.admin.billing.units.currencyNone')"
      />
    </Field>
    <Field>
      <FieldLabel for="unit-price">{{ t('dashboard.admin.billing.units.priceInput') }}</FieldLabel>
      <NumberInput
        id="unit-price"
        v-model="price"
        data-unit-price
        required
        class="w-28!"
        :min="0"
      />
    </Field>
    <Field>
      <FieldLabel for="unit-batch">{{ t('dashboard.admin.billing.units.batch') }}</FieldLabel>
      <NumberInput
        id="unit-batch"
        v-model="batchSize"
        data-unit-batch
        required
        class="w-28!"
        :min="1"
      />
    </Field>
  </FormDialog>
  <ConfirmDialog
    v-model:open="asking"
    tone="default"
    :title="t('dashboard.admin.billing.units.confirmTitle', { unit: unitName(unitKey) })"
    :consequences="consequences"
    :action="t('dashboard.admin.billing.units.save')"
    :pending="author.isPending.value"
    @confirm="confirmSave"
  />
</template>
