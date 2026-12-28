<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The controls a person types in, and the parts around them.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { Checkbox } from '@/components/ui/checkbox';
import { ColorPicker } from '@/components/ui/color-picker';
import { Field, FieldError, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { InputGroup, InputGroupAddon, InputGroupInput } from '@/components/ui/input-group';
import { Label } from '@/components/ui/label';
import { Spinner } from '@/components/ui/spinner';
import { Textarea } from '@/components/ui/textarea';

import { lookOf, type ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
const id = useId();
const look = computed(() => lookOf(props.state));
const value = computed<string>(() => t('dashboard.catalog.controls.demo.value'));
// The sign before a handle reads the same in every language.
const handleSign = '@';
</script>

<template>
  <ColorPicker
    v-if="family === 'color-picker'"
    model-value="#9146FF"
    :label="t('dashboard.catalog.controls.demo.choice')"
    v-bind="look"
  />
  <Field v-else-if="family === 'field'">
    <FieldLabel :for="id">{{ t('dashboard.catalog.controls.demo.label') }}</FieldLabel>
    <Input :id="id" :model-value="value" v-bind="look" />
    <FieldError v-if="state === 'error'">{{ t('dashboard.catalog.controls.demo.wrong') }}</FieldError>
  </Field>
  <Input
    v-else-if="family === 'input'"
    :model-value="value"
    :aria-label="t('dashboard.catalog.controls.demo.label')"
    v-bind="look"
  />
  <InputGroup v-else-if="family === 'input-group'">
    <InputGroupAddon>{{ handleSign }}</InputGroupAddon>
    <InputGroupInput
      :model-value="value"
      :aria-label="t('dashboard.catalog.controls.demo.label')"
      v-bind="look"
    />
    <InputGroupAddon v-if="state === 'busy'" align="inline-end"><Spinner /></InputGroupAddon>
  </InputGroup>
  <div v-else-if="family === 'label'" class="flex items-center gap-2">
    <Checkbox :id="id" class="peer" :disabled="look.disabled" />
    <Label :for="id">{{ t('dashboard.catalog.controls.demo.label') }}</Label>
  </div>
  <Textarea
    v-else-if="family === 'textarea'"
    :model-value="value"
    :aria-label="t('dashboard.catalog.controls.demo.label')"
    v-bind="look"
  />
</template>
