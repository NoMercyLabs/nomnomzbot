<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a savings jar: a name, an optional line about it, a goal, an icon and the take-out cap.
import { useId } from 'vue';

import AssetPicker from '@/components/layout/AssetPicker.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import NumberInput from '@/components/layout/NumberInput.vue';

import type { JarForm } from '../economyForms';

const form = defineModel<JarForm>('form', { required: true });
const id = useId();
</script>

<template>
  <Field>
    <FieldLabel :for="`${id}-name`">{{ $t('dashboard.economy.jars.dialog.name') }}</FieldLabel>
    <Input
      :id="`${id}-name`"
      v-model="form.name"
      autocomplete="off"
      :aria-label="$t('dashboard.economy.jars.dialog.name')"
    />
  </Field>
  <Field>
    <FieldLabel :for="`${id}-about`">{{ $t('dashboard.economy.jars.dialog.about') }}</FieldLabel>
    <Input
      :id="`${id}-about`"
      v-model="form.description"
      autocomplete="off"
      :aria-label="$t('dashboard.economy.jars.dialog.about')"
    />
  </Field>
  <Field>
    <FieldLabel :for="`${id}-goal`">{{ $t('dashboard.economy.jars.dialog.goal') }}</FieldLabel>
    <NumberInput
      :id="`${id}-goal`"
      v-model="form.goal"
      optional
      :min="1"
      :aria-label="$t('dashboard.economy.jars.dialog.goal')"
    />
  </Field>
  <Field>
    <FieldLabel>{{ $t('dashboard.economy.jars.dialog.icon') }}</FieldLabel>
    <AssetPicker
      kind="image"
      :value="form.iconUrl"
      :label="$t('dashboard.economy.jars.dialog.icon')"
      @update="form.iconUrl = $event"
    />
  </Field>
  <Field>
    <div class="flex items-center gap-1.5">
      <FieldLabel :for="`${id}-cap`">{{ $t('dashboard.economy.jars.dialog.maxWithdrawal') }}</FieldLabel>
      <FieldInfo>{{ $t('dashboard.economy.jars.dialog.maxWithdrawalHelp') }}</FieldInfo>
    </div>
    <NumberInput
      :id="`${id}-cap`"
      v-model="form.maxWithdrawal"
      optional
      :min="1"
      :aria-label="$t('dashboard.economy.jars.dialog.maxWithdrawal')"
    />
  </Field>
</template>
