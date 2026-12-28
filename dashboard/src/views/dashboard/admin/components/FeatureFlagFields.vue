<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of one platform feature flag. The key is fixed once the flag exists.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBillingTiers } from '@/api/adminBilling';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import { Field, FieldError, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

import { isRolloutValid, type FlagForm } from './featureFlagForm';

defineProps<{ saved: boolean }>();

const form = defineModel<FlagForm>('form', { required: true });

const base = useId();
const rolloutValid = computed(() => isRolloutValid(form.value));

const { t } = useI18n();

const tiers = useBillingTiers();

// Only what can really gate a channel: the one consent a person can give in the product, and the two modes.
const known = {
  requiresConsent: ['age_18_gambling'],
  deploymentMode: ['saas', 'self_host'],
} as const;

type Condition = 'minTierKey' | keyof typeof known;

const conditions = [
  'minTierKey',
  'requiresConsent',
  'deploymentMode',
] as const satisfies readonly Condition[];

const wordsOf = (condition: Condition): string => `dashboard.admin.featureFlags.choices.${condition}`;

function knownChoices(condition: Condition): Choice[] {
  if (condition === 'minTierKey')
    return (tiers.data.value ?? []).map((tier) => ({ value: tier.key, label: tier.displayName }));

  return known[condition].map((value) => ({ value, label: t(`${wordsOf(condition)}.${value}`) }));
}

// A stored value outside the list stays visible, so an old flag never looks as if it has no condition.
function choices(condition: Condition): Choice[] {
  const stored = form.value[condition];
  const listed: Choice[] = [
    { value: '', label: t(`${wordsOf(condition)}.none`) },
    ...knownChoices(condition),
  ];

  return listed.some((choice) => choice.value === stored)
    ? listed
    : [...listed, { value: stored, label: stored }];
}
</script>

<template>
  <Field>
    <FieldLabel :for="`${base}-key`">{{ $t('dashboard.admin.featureFlags.fields.key') }}</FieldLabel>
    <Input :id="`${base}-key`" v-model="form.key" data-field="key" :disabled="saved" />
  </Field>
  <Field>
    <FieldLabel :for="`${base}-description`">
      {{ $t('dashboard.admin.featureFlags.fields.description') }}
    </FieldLabel>
    <Input :id="`${base}-description`" v-model="form.description" data-field="description" />
  </Field>
  <LabeledSwitch
    v-model="form.isEnabledGlobally"
    data-field="isEnabledGlobally"
    :label="$t('dashboard.admin.featureFlags.fields.isEnabledGlobally')"
  />
  <Field :data-invalid="!rolloutValid">
    <FieldLabel :for="`${base}-rollout`">
      {{ $t('dashboard.admin.featureFlags.fields.rolloutPercentage') }}
    </FieldLabel>
    <Input
      :id="`${base}-rollout`"
      :model-value="form.rolloutPercentage"
      data-field="rolloutPercentage"
      type="number"
      min="0"
      max="100"
      :aria-invalid="!rolloutValid"
      @update:model-value="form.rolloutPercentage = String($event)"
    />
    <FieldError v-if="!rolloutValid">
      {{ $t('dashboard.admin.featureFlags.rolloutRange') }}
    </FieldError>
  </Field>
  <Field v-for="condition in conditions" :key="condition">
    <FieldLabel :for="`${base}-${condition}`">
      {{ $t(`dashboard.admin.featureFlags.fields.${condition}`) }}
    </FieldLabel>
    <OptionSelect
      :id="`${base}-${condition}`"
      v-model="form[condition]"
      :data-field="condition"
      :options="choices(condition)"
    />
    <InlineNotice
      v-if="condition === 'minTierKey' && tiers.isError.value"
      tone="error"
      compact
      :error="tiers.error.value"
      :on-retry="() => tiers.refetch()"
    >
      {{ $t('dashboard.admin.billing.tiers.error') }}
    </InlineNotice>
  </Field>
</template>
