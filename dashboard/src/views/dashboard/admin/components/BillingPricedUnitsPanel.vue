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
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { centsAsMoney } from '@/lib/number';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';

import { wholeNumber } from './tierForm';

const { t, n, locale } = useI18n();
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

const currencyCode = /^[A-Z]{3}$/;

// The price as the server takes it, or null while a field is empty or wrong.
const typed = computed<AuthorPricedUnitRequest | null>(() => {
  const name = unitKey.value.trim();
  const code = currency.value.trim().toUpperCase();
  const minorUnits = wholeNumber(price.value, 0);
  const batch = wholeNumber(batchSize.value, 1);

  if (name === '' || !currencyCode.test(code) || minorUnits === null || batch === null)
    return null;

  return {
    unitKey: name,
    currency: code,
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
        :title="unit.unitKey"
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
    :disabled-reason="typed === null ? $t('common.off.fillIn') : undefined"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="unit-key">{{ t('dashboard.admin.billing.units.key') }}</FieldLabel>
      <Input id="unit-key" v-model="unitKey" data-unit-key />
    </Field>
    <Field>
      <FieldLabel for="unit-currency">{{ t('dashboard.admin.billing.units.currency') }}</FieldLabel>
      <Input
        id="unit-currency"
        v-model="currency"
        data-unit-currency
        class="w-28!"
        maxlength="3"
      />
    </Field>
    <Field>
      <FieldLabel for="unit-price">{{ t('dashboard.admin.billing.units.priceInput') }}</FieldLabel>
      <Input
        id="unit-price"
        v-model="price"
        data-unit-price
        type="number"
        class="w-28!"
        min="0"
      />
    </Field>
    <Field>
      <FieldLabel for="unit-batch">{{ t('dashboard.admin.billing.units.batch') }}</FieldLabel>
      <Input
        id="unit-batch"
        v-model="batchSize"
        data-unit-batch
        type="number"
        class="w-28!"
        min="1"
      />
    </Field>
  </FormDialog>
  <ConfirmDialog
    v-model:open="asking"
    tone="default"
    :title="t('dashboard.admin.billing.units.confirmTitle', { unit: typed?.unitKey ?? '' })"
    :consequences="consequences"
    :action="t('dashboard.admin.billing.units.save')"
    :pending="author.isPending.value"
    @confirm="confirmSave"
  />
</template>
