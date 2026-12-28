<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The controls a person picks a value with.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { Checkbox } from '@/components/ui/checkbox';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Slider } from '@/components/ui/slider';
import { Switch } from '@/components/ui/switch';

import { lookOf, type ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
const look = computed(() => lookOf(props.state));
// Only the chosen radio holds the focus line; its neighbor shows the rest of the state.
const neighborLook = computed(() => ({ ...look.value, 'data-focus-shown': undefined }));
</script>

<template>
  <Checkbox
    v-if="family === 'checkbox'"
    :model-value="true"
    :aria-label="t('dashboard.catalog.controls.demo.choice')"
    v-bind="look"
  />
  <RadioGroup
    v-else-if="family === 'radio-group'"
    model-value="first"
    class="flex gap-4"
    :disabled="look.disabled"
  >
    <RadioGroupItem
      value="first"
      :aria-label="t('dashboard.catalog.controls.demo.first')"
      v-bind="look"
    />
    <RadioGroupItem
      value="second"
      :aria-label="t('dashboard.catalog.controls.demo.second')"
      v-bind="neighborLook"
    />
  </RadioGroup>
  <Select v-else-if="family === 'select'" model-value="first" :disabled="look.disabled">
    <SelectTrigger
      class="w-full"
      :aria-label="t('dashboard.catalog.controls.demo.choice')"
      v-bind="look"
    >
      <SelectValue />
    </SelectTrigger>
    <SelectContent>
      <SelectItem value="first">{{ t('dashboard.catalog.controls.demo.first') }}</SelectItem>
      <SelectItem value="second">{{ t('dashboard.catalog.controls.demo.second') }}</SelectItem>
    </SelectContent>
  </Select>
  <div v-else-if="family === 'slider'" class="w-full py-2" :data-focus-shown="look['data-focus-shown']">
    <Slider
      :model-value="[40]"
      :label="t('dashboard.catalog.controls.demo.choice')"
      :disabled="look.disabled"
    />
  </div>
  <Switch
    v-else-if="family === 'switch'"
    :model-value="true"
    :aria-label="t('dashboard.catalog.controls.demo.choice')"
    v-bind="look"
  />
</template>
