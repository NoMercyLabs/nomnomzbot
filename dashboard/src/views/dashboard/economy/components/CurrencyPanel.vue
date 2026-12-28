<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's currency: its name, the balance a new viewer starts with, and the cap. A channel with no
// currency yet gets the same form, and saving it sets the currency up.
// A change made elsewhere never overwrites what is being typed here.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCurrencyConfig, useSaveCurrencyConfig, type CurrencyConfig } from '@/api/economy';
import AssetPicker from '@/components/layout/AssetPicker.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import type { PanelState } from '@/composables/usePanelState';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';
import { errorText, fieldErrorLines } from '@/lib/errors';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const currency = useCurrencyConfig(channelId);
const save = useSaveCurrencyConfig(channelId);

const error = ref<string | undefined>(undefined);

type CurrencyForm = {
  enabled: boolean;
  name: string;
  plural: string;
  starting: number;
  max: number | '';
  decimals: number;
  iconUrl: string;
};

const unloaded = {
  enabled: false,
  name: '',
  plural: '',
  starting: 0,
  max: '',
  decimals: 0,
  iconUrl: '',
} as const satisfies CurrencyForm;

// The form shows what the server sent. A channel with no saved row gets the server's defaults, so the
// view keeps no default of its own.
function formOf(row: CurrencyConfig | null | undefined) {
  if (!row)
    return unloaded;

  return {
    enabled: row.isEnabled,
    name: row.currencyName,
    plural: row.currencyNamePlural ?? '',
    starting: Number(row.startingBalance),
    max: row.maxBalance === null || row.maxBalance === undefined
      ? ''
      : Number(row.maxBalance),
    decimals: Number(row.decimalPlaces),
    iconUrl: row.iconUrl ?? '',
  } as const satisfies CurrencyForm;
}

function blankToNull(value: string): string | null {
  return value.trim() === ''
    ? null
    : value.trim();
}

const {
  draft,
  dirty,
  discard,
  submit: saveDraft,
} = useSettingsDraft<CurrencyForm>({
  saved: () => formOf(currency.data.value),
  writable: () => can('economy:config:write'),
  send: (form) => save.mutateAsync({
    currencyName: form.name.trim(),
    currencyNamePlural: blankToNull(form.plural),
    isEnabled: form.enabled,
    startingBalance: form.starting,
    maxBalance: form.max === ''
      ? null
      : form.max,
    decimalPlaces: form.decimals,
    iconUrl: blankToNull(form.iconUrl),
  }),
  refused: (failure) => {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  },
});

const state = computed<PanelState>(() => {
  if (currency.isError.value)
    return 'error';

  return currency.isPending.value
    ? 'loading'
    : 'ready';
});

const { check } = useTouched();

async function submit(): Promise<void> {
  if (!check()) return;

  error.value = undefined;
  await saveDraft();
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.economy.currency.title')"
    :description="$t('dashboard.economy.currency.description')"
    :state="state"
    :error-text="$t('dashboard.economy.currency.error')"
    pad
    class="max-w-2xl"
    :error="currency.error.value"
    @retry="currency.refetch()"
  >
    <form
      id="currency-form"
      class="flex flex-col gap-4"
      data-currency-form
      @submit.prevent="submit"
    >
      <RowGroup>
        <SettingRow
          :readonly="!can('economy:config:write')"
          v-model="draft.enabled"
          waits
          :title="$t('dashboard.economy.currency.enabled')"
          :description="$t('dashboard.economy.currency.enabledHelp')"
        />
      </RowGroup>
      <div class="grid gap-4 sm:grid-cols-2">
        <Field>
          <FieldLabel for="currency-name">{{ $t("dashboard.economy.currency.name") }}</FieldLabel>
          <Input
            id="currency-name"
            v-model="draft.name"
            required
            autocomplete="off"
            :aria-label="$t('dashboard.economy.currency.name')"
          />
        </Field>
        <Field>
          <FieldLabel for="currency-plural">{{
            $t("dashboard.economy.currency.plural")
          }}</FieldLabel>
          <Input
            id="currency-plural"
            v-model="draft.plural"
            autocomplete="off"
            :aria-label="$t('dashboard.economy.currency.plural')"
          />
        </Field>
        <Field>
          <FieldLabel for="currency-starting">{{
            $t("dashboard.economy.currency.starting")
          }}</FieldLabel>
          <NumberInput
            id="currency-starting"
            v-model="draft.starting"
            :aria-label="$t('dashboard.economy.currency.starting')"
          />
        </Field>
        <Field>
          <div data-field-hint-row class="-my-2 flex items-center gap-0">
            <FieldLabel for="currency-max">{{ $t("dashboard.economy.currency.max") }}</FieldLabel>
            <FieldInfo>{{ $t("dashboard.economy.currency.maxHelp") }}</FieldInfo>
          </div>
          <NumberInput
            id="currency-max"
            v-model="draft.max"
            optional
            :aria-label="$t('dashboard.economy.currency.max')"
          />
        </Field>
        <Field>
          <FieldLabel for="currency-decimals">{{
            $t("dashboard.economy.currency.decimals")
          }}</FieldLabel>
          <NumberInput
            id="currency-decimals"
            v-model="draft.decimals"
            :aria-label="$t('dashboard.economy.currency.decimals')"
          />
        </Field>
        <Field>
          <FieldLabel>{{ $t("dashboard.economy.currency.icon") }}</FieldLabel>
          <AssetPicker
            kind="image"
            :value="draft.iconUrl"
            :label="$t('dashboard.economy.currency.icon')"
            @update="draft.iconUrl = $event"
          />
        </Field>
      </div>
      <InlineNotice v-if="error" tone="error" compact>{{ error }}</InlineNotice>
    </form>
    <template v-if="state === 'ready' && can('economy:config:write')" #footer>
      <EditorFooter
        form="currency-form"
        :dirty="dirty"
        :saving="save.isPending.value"
        @discard="discard"
      />
    </template>
  </PanelCard>
</template>
