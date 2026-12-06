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

import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Field, FieldError, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

import { isRolloutValid, type FlagForm } from './featureFlagForm';

defineProps<{ saved: boolean }>();

const form = defineModel<FlagForm>('form', { required: true });

const base = useId();
const rolloutValid = computed(() => isRolloutValid(form.value));

const conditions = ['minTierKey', 'requiresConsent', 'deploymentMode'] as const;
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
    <Input :id="`${base}-${condition}`" v-model="form[condition]" :data-field="condition" />
  </Field>
</template>
